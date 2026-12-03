using AttenuatorConsole.Core.Transport;

namespace AttenuatorConsole.Core.Protocol;

/// <summary>
/// Serialises commands to one ACM. The link is simplex and replies carry no prefix
/// (e.g. "POS?" → "2400"), so exactly one command is in flight at a time:
/// send → wait for one reply line (or timeout) → hand the reply to that command → next.
/// Events are raised on a background thread.
/// </summary>
public sealed class AcmSession : IDisposable
{
    private readonly ITransport _transport;
    private readonly Func<ProtocolSettings> _proto;
    private readonly LinkedList<AcmCommand> _queue = new();
    private readonly object _lock = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _cts = new();
    private TaskCompletionSource<string>? _waiter;
    private bool _busy;
    private Task? _worker;

    /// <summary>Raised just before a command is written.</summary>
    public event Action<AcmCommand>? Sending;
    /// <summary>Raised after a command finished: reply line, or null (no reply / timeout).</summary>
    public event Action<AcmCommand, string?>? Completed;
    /// <summary>A line arrived while no command was waiting for one.</summary>
    public event Action<string>? Unsolicited;
    /// <summary>Writing failed (port closed / adapter removed). The session stops.</summary>
    public event Action<Exception>? Faulted;

    /// <summary>Pause after a no-reply command and between commands (ms).</summary>
    public int NoReplyDelayMs { get; init; } = 30;
    public int GapMs { get; init; } = 15;

    public AcmSession(ITransport transport, Func<ProtocolSettings> proto)
    {
        _transport = transport;
        _proto = proto;
    }

    /// <summary>Commands queued or in flight.</summary>
    public int Pending { get { lock (_lock) return _queue.Count + (_busy ? 1 : 0); } }

    public void Start()
    {
        _transport.LineReceived += OnLine;
        _worker = Task.Run(() => RunAsync(_cts.Token));
    }

    public void Enqueue(AcmCommand cmd, bool front = false)
    {
        if (string.IsNullOrEmpty(cmd.Text)) return;
        lock (_lock)
        {
            if (front) _queue.AddFirst(cmd); else _queue.AddLast(cmd);
        }
        _signal.Release();
    }

    private void OnLine(string line)
    {
        var w = Interlocked.Exchange(ref _waiter, null);
        if (w != null) w.TrySetResult(line);
        else Unsolicited?.Invoke(line);
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await _signal.WaitAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }

            AcmCommand cmd;
            lock (_lock)
            {
                if (_queue.Count == 0) continue;
                cmd = _queue.First!.Value;
                _queue.RemoveFirst();
                _busy = true;
            }

            try
            {
                var p = _proto();
                Sending?.Invoke(cmd);
                string? reply = null;
                if (cmd.NoReply)
                {
                    await _transport.WriteAsync(cmd.Text + p.EolChars, ct).ConfigureAwait(false);
                    await Task.Delay(NoReplyDelayMs, ct).ConfigureAwait(false);
                }
                else
                {
                    var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                    Volatile.Write(ref _waiter, tcs);
                    await _transport.WriteAsync(cmd.Text + p.EolChars, ct).ConfigureAwait(false);
                    var done = await Task.WhenAny(tcs.Task, Task.Delay(p.TimeoutMs, ct)).ConfigureAwait(false);
                    Interlocked.CompareExchange(ref _waiter, null, tcs);
                    if (done == tcs.Task) reply = tcs.Task.Result;
                }
                Completed?.Invoke(cmd, reply);
                await Task.Delay(GapMs, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Faulted?.Invoke(ex);
                break;
            }
            finally
            {
                lock (_lock) _busy = false;
            }
        }
    }

    public void Dispose()
    {
        _transport.LineReceived -= OnLine;
        _cts.Cancel();
        Interlocked.Exchange(ref _waiter, null)?.TrySetCanceled();
        lock (_lock) _queue.Clear();
        try { _worker?.Wait(500); } catch { /* cancelled */ }
        _cts.Dispose();
    }
}
