using System.Globalization;
using AttenuatorConsole.Core.Protocol;
using AttenuatorConsole.Core.Transport;

namespace AttenuatorConsole.Core.Device;

public enum DeviceStatus { Off, Sync, Ready, Busy, NoResponse }

public enum LogKind { Tx, Rx, Sys, Err, Ok }

/// <summary>Log entry: either raw protocol text, or a localisation key + arguments.</summary>
public sealed record LogEvent(LogKind Kind, string? Raw = null, string? Key = null, params object?[] Args)
{
    public static LogEvent Text(LogKind k, string raw) => new(k, raw);
    public static LogEvent Loc(LogKind k, string key, params object?[] args) => new(k, null, key, args);

    /// <summary>Render in the given language. Raw + Key = raw text followed by the localised note.</summary>
    public string Format(string lang)
    {
        var loc = Key == null ? null : Localization.Strings.Get(lang, Key, Args ?? []);
        return Raw == null ? loc ?? "" : loc == null ? Raw : Raw + "   " + loc;
    }
}

public enum ControlResult { Ok, NotConnected, Busy, NotReady }

/// <summary>
/// State + behaviour of one attenuator station, independent of the UI.
/// All state changes and events happen through the supplied <c>invoke</c> delegate
/// (the UI dispatcher in the app, direct call in tests).
/// </summary>
public sealed class AttenuatorController : IDisposable
{
    private readonly Func<ProtocolSettings> _proto;
    private readonly Action<Action> _invoke;
    private readonly Func<DateTime> _now;
    private ITransport? _transport;
    private AcmSession? _session;
    private Timer? _fast, _slow;
    private DateTime _moveStart;
    private int _missedStat;

    public AttenuatorController(Func<ProtocolSettings> proto, Action<Action>? invoke = null, Func<DateTime>? now = null)
    {
        _proto = proto;
        _invoke = invoke ?? (a => a());
        _now = now ?? (() => DateTime.UtcNow);
    }

    public int MinPos { get; set; } = 425;
    public int MaxPos { get; set; } = 8000;
    /// <summary>Also log the automatic polling traffic.</summary>
    public bool ShowPolling { get; set; }
    public TimeSpan MoveTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public DeviceStatus Status { get; private set; } = DeviceStatus.Off;
    public int? Position { get; private set; }
    public int? Target { get; private set; }
    public bool Arrived { get; private set; }
    /// <summary>Transmission in % (TRA? returns 0.1 % units).</summary>
    public double? Transmission { get; private set; }
    public string? Energy { get; private set; }
    public string? Reference { get; private set; }
    public string? AverageCount { get; private set; }
    public string? CycleTime { get; private set; }
    public bool? LoopActive { get; private set; }

    public bool IsConnected => _transport != null;
    public bool IsDemo => _transport?.IsDemo == true;
    public string? LinkDescription => _transport?.Description;
    public bool CanControl => IsConnected && Status == DeviceStatus.Ready;
    internal int PendingCommands => _session?.Pending ?? 0;

    /// <summary>Raised after any state change.</summary>
    public event Action? Changed;
    public event Action<LogEvent>? Logged;

    // ------------------------------------------------------------------ connection

    /// <summary>Attach an already-open transport, start the command worker, sync and poll.</summary>
    public void Connect(ITransport transport)
    {
        if (IsConnected) Disconnect();
        _transport = transport;
        _session = new AcmSession(transport, _proto);
        _session.Sending += c => _invoke(() => OnSending(c));
        _session.Completed += (c, r) => _invoke(() => OnCompleted(c, r));
        _session.Unsolicited += l => _invoke(() => Log(new LogEvent(LogKind.Rx, l, "noPending")));
        _session.Faulted += ex => _invoke(() => OnFaulted(ex));

        Status = DeviceStatus.Sync;
        Position = Target = null;
        Arrived = false;
        Transmission = null; Energy = Reference = AverageCount = CycleTime = null; LoopActive = null;
        _missedStat = 0;
        Log(transport.IsDemo ? LogEvent.Loc(LogKind.Sys, "demoConn") : LogEvent.Loc(LogKind.Sys, "connected", transport.Description));
        _session.Start();

        // Initial sync: status, position (→ slider), transmission, energy, parameters
        foreach (var k in new[] { QueryKey.Stat, QueryKey.Pos, QueryKey.Tra, QueryKey.Egy, QueryKey.Ref, QueryKey.Ave, QueryKey.Cyc, QueryKey.Statr })
            Query(k);

        var p = _proto();
        _fast = new Timer(_ => _invoke(PollFast), null, Math.Max(100, p.PollMs), Math.Max(100, p.PollMs));
        _slow = new Timer(_ => _invoke(PollSlow), null, Math.Max(200, p.SlowPollMs), Math.Max(200, p.SlowPollMs));
        Changed?.Invoke();
    }

    public void Disconnect() => Disconnect(LogEvent.Loc(LogKind.Sys, "disconnected"));

    private void Disconnect(LogEvent? reason)
    {
        if (!IsConnected) return;
        _fast?.Dispose(); _slow?.Dispose(); _fast = _slow = null;
        _session?.Dispose(); _session = null;
        try { _transport?.Dispose(); } catch { /* ignore */ }
        _transport = null;
        Status = DeviceStatus.Off;
        Target = null;
        if (reason != null) Log(reason);
        Changed?.Invoke();
    }

    /// <summary>Re-arm the polling timers after protocol timing changed.</summary>
    public void RestartPolling()
    {
        if (!IsConnected) return;
        var p = _proto();
        _fast?.Change(Math.Max(100, p.PollMs), Math.Max(100, p.PollMs));
        _slow?.Change(Math.Max(200, p.SlowPollMs), Math.Max(200, p.SlowPollMs));
    }

    private void PollFast()
    {
        if (!IsConnected || PendingCommands > 0) return;
        Query(QueryKey.Stat, true); Query(QueryKey.Pos, true); Query(QueryKey.Tra, true);
    }

    private void PollSlow()
    {
        if (!IsConnected || PendingCommands > 2) return;
        Query(QueryKey.Egy, true); Query(QueryKey.Ref, true);
    }

    // ------------------------------------------------------------------ commands

    public void Query(QueryKey key, bool quiet = false) =>
        _session?.Enqueue(new AcmCommand(_proto().QueryFor(key), key, Quiet: quiet));

    public void ReadInfo()
    {
        Query(QueryKey.Ave); Query(QueryKey.Cyc); Query(QueryKey.Statr);
    }

    public ControlResult CheckControl() =>
        !IsConnected ? ControlResult.NotConnected :
        Status == DeviceStatus.Busy ? ControlResult.Busy :
        Status != DeviceStatus.Ready ? ControlResult.NotReady : ControlResult.Ok;

    public int Clamp(int v) => Math.Clamp(v, MinPos, Math.Max(MinPos, MaxPos));

    /// <summary>Send POS=v (clamped to the safety limits), then read the position back.</summary>
    public ControlResult MoveTo(int value)
    {
        var r = CheckControl();
        if (r != ControlResult.Ok) return r;
        var v = Clamp(value);
        Target = v;
        Arrived = false;
        _moveStart = _now();
        _session!.Enqueue(new AcmCommand(ProtocolSettings.Fill(_proto().PosSet, v), NoReply: true), front: true);
        Query(QueryKey.Pos, true);
        Changed?.Invoke();
        return ControlResult.Ok;
    }

    /// <summary>Jog from the current target (or position) by delta steps.</summary>
    public ControlResult Jog(int delta) => MoveTo((Target ?? Position ?? MinPos) + delta);

    public ControlResult Home()
    {
        var r = CheckControl();
        if (r != ControlResult.Ok) return r;
        Target = null;
        Arrived = false;
        _session!.Enqueue(new AcmCommand(_proto().Home, NoReply: true), front: true);
        Log(LogEvent.Loc(LogKind.Sys, "homeSent"));
        Changed?.Invoke();
        return ControlResult.Ok;
    }

    /// <summary>Free command typed by the user. Queries (ending in '?') wait for a reply.</summary>
    public void SendRaw(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || _session == null) return;
        _session.Enqueue(new AcmCommand(text, _proto().KeyOf(text), NoReply: !text.EndsWith('?')), front: true);
    }

    // ------------------------------------------------------------------ responses

    private void OnSending(AcmCommand c)
    {
        if (!c.Quiet || ShowPolling) Log(LogEvent.Text(LogKind.Tx, ProtocolSettings.Visible(c.Text + _proto().EolChars)));
    }

    private void OnCompleted(AcmCommand c, string? reply)
    {
        if (!IsConnected) return;
        if (reply != null)
        {
            if (!c.Quiet || ShowPolling) Log(LogEvent.Text(LogKind.Rx, reply));
            Apply(c.Key, reply);
        }
        else if (c.Key == QueryKey.Stat && ++_missedStat >= 3 && Status != DeviceStatus.NoResponse)
        {
            Status = DeviceStatus.NoResponse;
            Log(LogEvent.Loc(LogKind.Err, "noRespStat"));
        }
        Changed?.Invoke();
    }

    internal void Apply(QueryKey key, string line)
    {
        bool isNum = double.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out var n);
        switch (key)
        {
            case QueryKey.Stat:
                if (line.Equals("READY", StringComparison.OrdinalIgnoreCase)) SetStatus(DeviceStatus.Ready);
                else if (line.Equals("BUSY", StringComparison.OrdinalIgnoreCase)) SetStatus(DeviceStatus.Busy);
                else Log(LogEvent.Loc(LogKind.Err, "badStat", line));
                break;
            case QueryKey.Pos:
                if (isNum) SetPosition((int)Math.Round(n));
                else Log(LogEvent.Loc(LogKind.Err, "badPos", line));
                break;
            case QueryKey.Tra: if (isNum) Transmission = n / 10.0; break;
            case QueryKey.Egy: Energy = line; break;
            case QueryKey.Ref: Reference = line; break;
            case QueryKey.Ave: AverageCount = line; break;
            case QueryKey.Cyc: CycleTime = line; break;
            case QueryKey.Statr: LoopActive = line.Equals("TRUE", StringComparison.OrdinalIgnoreCase); break;
        }
    }

    private void SetStatus(DeviceStatus s)
    {
        _missedStat = 0;
        if (Status == s) return;
        if (Status != DeviceStatus.Sync || s == DeviceStatus.Busy)
            Log(LogEvent.Loc(s == DeviceStatus.Ready ? LogKind.Ok : LogKind.Err, "status", s.ToString().ToUpperInvariant()));
        Status = s;
    }

    private void SetPosition(int p)
    {
        bool first = Position == null;
        Position = p;
        if (first) Log(LogEvent.Loc(LogKind.Sys, "synced", p));
        if (Target is int t)
        {
            if (p == t)
            {
                Target = null;
                Arrived = true;
                Log(LogEvent.Loc(LogKind.Ok, "reached", p));
            }
            else if (_now() - _moveStart > MoveTimeout)
            {
                Log(LogEvent.Loc(LogKind.Err, "timeout30", t, p));
                Target = null;
            }
        }
    }

    private void OnFaulted(Exception ex)
    {
        if (!IsConnected) return;
        Disconnect(LogEvent.Loc(LogKind.Err, "portLost", ex.Message));
    }

    private void Log(LogEvent e) => Logged?.Invoke(e);

    public void Dispose() => Disconnect(null);
}
