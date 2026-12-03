using System.Globalization;
using System.Text.RegularExpressions;
using AttenuatorConsole.Core.Protocol;

namespace AttenuatorConsole.Core.Transport;

/// <summary>Simulated ACM: answers queries, moves the motor at ~1500 steps/s after POS=, HOME → 4200.</summary>
public sealed class DemoTransport : ITransport
{
    private readonly Func<ProtocolSettings> _proto;
    private readonly Func<(int Min, int Max)> _range;
    private readonly object _lock = new();
    private readonly Timer _motion;
    private readonly Random _rng = new();
    private int _pos;
    private int? _target;
    private bool _disposed;

    public event Action<string>? LineReceived;
    public string Description => "Demo";
    public bool IsDemo => true;

    /// <summary>Current simulated position (for tests).</summary>
    public int Position { get { lock (_lock) return _pos; } }

    public DemoTransport(Func<ProtocolSettings> proto, Func<(int Min, int Max)> range, int startPos = 4000, int stepPerTick = 45, int tickMs = 30)
    {
        _proto = proto;
        _range = range;
        _pos = startPos;
        _motion = new Timer(_ =>
        {
            lock (_lock)
            {
                if (_target is not int t || t == _pos) { _target = null; return; }
                _pos += Math.Sign(t - _pos) * Math.Min(Math.Abs(t - _pos), stepPerTick);
            }
        }, null, tickMs, tickMs);
    }

    public Task WriteAsync(string text, CancellationToken ct = default)
    {
        if (_disposed) throw new IOException("Demo transport closed.");
        var p = _proto();
        var cmd = text.TrimEnd('\r', '\n');
        int pos; lock (_lock) pos = _pos;
        var (min, max) = _range();
        int tra = (int)Math.Round(100 + 900.0 * Math.Clamp((pos - min) / (double)Math.Max(1, max - min), 0, 1));

        string? reply = null;
        if (cmd == p.StatQ) reply = "READY";
        else if (cmd == p.PosQ) reply = pos.ToString(CultureInfo.InvariantCulture);
        else if (cmd == p.TraQ) reply = tra.ToString(CultureInfo.InvariantCulture);
        else if (cmd == p.EgyQ) reply = (tra * 0.0052 * (1 + (_rng.NextDouble() - 0.5) * 0.02)).ToString("0.000", CultureInfo.InvariantCulture);
        else if (cmd == p.RefQ) reply = "5.200";
        else if (cmd == p.AveQ) reply = "10";
        else if (cmd == p.CycQ) reply = "100";
        else if (cmd == p.StatrQ) reply = "FALSE";
        else if (cmd == p.Home) { lock (_lock) _target = 4200; }
        else
        {
            var re = "^" + Regex.Escape(p.PosSet).Replace(@"\{v4}", @"(\d+)").Replace(@"\{v}", @"(\d+)") + "$";
            var m = Regex.Match(cmd, re);
            if (m.Success) lock (_lock) _target = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            // anything else: ignored, like the real (error-tolerant) ACM
        }

        if (reply != null)
        {
            var delay = 10 + _rng.Next(25);
            _ = Task.Delay(delay, CancellationToken.None).ContinueWith(_ => { if (!_disposed) LineReceived?.Invoke(reply); }, TaskScheduler.Default);
        }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _disposed = true;
        _motion.Dispose();
    }
}
