using System.IO.Ports;
using System.Text;

namespace AttenuatorConsole.Core.Transport;

/// <summary>Serial link to an ACM via System.IO.Ports (real COMx names on Windows).</summary>
public sealed class SerialTransport : ITransport
{
    private readonly SerialPort _port;
    private readonly LineSplitter _splitter = new();
    private readonly object _writeLock = new();

    public event Action<string>? LineReceived;
    public string Description => $"{_port.PortName} @ {_port.BaudRate}";
    public bool IsDemo => false;

    public SerialTransport(string portName, int baud, int dataBits, Parity parity, StopBits stopBits, Handshake handshake)
    {
        _port = new SerialPort(portName, baud, parity, dataBits, stopBits)
        {
            Handshake = handshake,
            Encoding = Encoding.ASCII,
            ReadTimeout = 500,
            WriteTimeout = 1000,
            DtrEnable = false,
            RtsEnable = false,
        };
        _port.DataReceived += OnData;
    }

    /// <summary>Open the port. Throws UnauthorizedAccessException (port in use), IOException, ArgumentException…</summary>
    public void Open()
    {
        _port.Open();
        _port.DiscardInBuffer();
    }

    private void OnData(object sender, SerialDataReceivedEventArgs e)
    {
        try
        {
            var chunk = _port.ReadExisting();
            foreach (var line in _splitter.Push(chunk)) LineReceived?.Invoke(line);
        }
        catch (Exception) { /* port closing or removed: the next write reports the failure */ }
    }

    public Task WriteAsync(string text, CancellationToken ct = default)
    {
        lock (_writeLock)
        {
            if (!_port.IsOpen) throw new IOException($"{_port.PortName} is closed.");
            _port.Write(text);
        }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _port.DataReceived -= OnData;
        try { if (_port.IsOpen) _port.Close(); } catch { /* removed device */ }
        _port.Dispose();
    }

    public static Parity ParseParity(string s) => s switch { "even" => Parity.Even, "odd" => Parity.Odd, _ => Parity.None };
    public static StopBits ParseStopBits(int n) => n == 2 ? StopBits.Two : StopBits.One;
    public static Handshake ParseFlow(string s) => s == "hardware" ? Handshake.RequestToSend : Handshake.None;
}
