namespace AttenuatorConsole.Core.Transport;

/// <summary>A line-oriented link to one ACM (real serial port or the demo simulator).</summary>
public interface ITransport : IDisposable
{
    /// <summary>Raised (on a background thread) for every complete, non-empty, trimmed line received.</summary>
    event Action<string>? LineReceived;

    /// <summary>Human-readable name, e.g. "COM3 @ 9600" or "Demo".</summary>
    string Description { get; }

    bool IsDemo { get; }

    /// <summary>Write raw text (terminator already appended). Throws on I/O failure (e.g. USB adapter unplugged).</summary>
    Task WriteAsync(string text, CancellationToken ct = default);
}

/// <summary>Splits an incoming character stream into lines on CR, LF or CRLF.</summary>
public sealed class LineSplitter
{
    private readonly System.Text.StringBuilder _buf = new();

    public IEnumerable<string> Push(string chunk)
    {
        var lines = new List<string>();
        foreach (var ch in chunk)
        {
            if (ch is '\r' or '\n')
            {
                var line = _buf.ToString().Trim();
                _buf.Clear();
                if (line.Length > 0) lines.Add(line);
            }
            else _buf.Append(ch);
        }
        if (_buf.Length > 4096) _buf.Clear(); // garbage guard
        return lines;
    }
}
