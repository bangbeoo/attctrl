using System.Collections.Concurrent;
using AttenuatorConsole.Core.Config;
using AttenuatorConsole.Core.Device;
using AttenuatorConsole.Core.Localization;
using AttenuatorConsole.Core.Protocol;
using AttenuatorConsole.Core.Transport;
using Xunit;

namespace AttenuatorConsole.Tests;

/// <summary>Scripted fake ACM: answers queries from a dictionary, records every write.</summary>
internal sealed class FakeTransport : ITransport
{
    public readonly ConcurrentQueue<string> Written = new();
    public readonly ConcurrentDictionary<string, string> Answers = new();
    public bool Fail { get; set; }
    public event Action<string>? LineReceived;
    public string Description => "FAKE @ 9600";
    public bool IsDemo => false;

    public Task WriteAsync(string text, CancellationToken ct = default)
    {
        if (Fail) throw new IOException("unplugged");
        Written.Enqueue(text);
        var cmd = text.TrimEnd('\r', '\n');
        if (Answers.TryGetValue(cmd, out var a))
            _ = Task.Run(async () => { await Task.Delay(5); LineReceived?.Invoke(a); });
        return Task.CompletedTask;
    }

    public void Inject(string line) => LineReceived?.Invoke(line);
    public void Dispose() { }
}

public class CoreTests
{
    private static async Task Until(Func<bool> cond, int ms = 3000)
    {
        var end = DateTime.UtcNow.AddMilliseconds(ms);
        while (!cond())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException("condition not reached");
            await Task.Delay(10);
        }
    }

    [Fact]
    public void LineSplitter_handles_cr_lf_crlf_and_fragments()
    {
        var s = new LineSplitter();
        Assert.Empty(s.Push("RE"));
        Assert.Equal(["READY"], s.Push("ADY\r"));
        Assert.Equal(["2400", "123"], s.Push("\n2400\r\n 123 \n"));
        Assert.Empty(s.Push("\r\n\r"));
    }

    [Fact]
    public void Fill_and_KeyOf()
    {
        Assert.Equal("POS=2400", ProtocolSettings.Fill("POS={v}", 2400));
        Assert.Equal("POS=0425", ProtocolSettings.Fill("POS={v4}", 425));
        var p = new ProtocolSettings();
        Assert.Equal(QueryKey.Pos, p.KeyOf("POS?"));
        Assert.Equal(QueryKey.Statr, p.KeyOf("STATR?"));
        Assert.Equal(QueryKey.None, p.KeyOf("FOO?"));
        Assert.Equal("\r", p.EolChars);
        Assert.Equal("POS=1<CR>", ProtocolSettings.Visible("POS=1\r"));
        Assert.False(p.TrySet("pollMs", "50"));
        Assert.True(p.TrySet("pollMs", "250"));
        Assert.Equal(250, p.PollMs);
    }

    [Fact]
    public async Task Session_maps_each_reply_to_its_command_in_order()
    {
        var t = new FakeTransport();
        t.Answers["STAT?"] = "READY"; t.Answers["POS?"] = "2400"; t.Answers["TRA?"] = "512";
        var got = new ConcurrentQueue<(QueryKey, string?)>();
        using var s = new AcmSession(t, () => new ProtocolSettings());
        s.Completed += (c, r) => got.Enqueue((c.Key, r));
        s.Start();
        s.Enqueue(new AcmCommand("STAT?", QueryKey.Stat));
        s.Enqueue(new AcmCommand("POS=3000", NoReply: true));
        s.Enqueue(new AcmCommand("POS?", QueryKey.Pos));
        s.Enqueue(new AcmCommand("TRA?", QueryKey.Tra));
        await Until(() => got.Count == 4);
        Assert.Equal([(QueryKey.Stat, "READY"), (QueryKey.None, null), (QueryKey.Pos, "2400"), (QueryKey.Tra, "512")], got.ToArray());
        Assert.Equal(["STAT?\r", "POS=3000\r", "POS?\r", "TRA?\r"], t.Written.ToArray());
    }

    [Fact]
    public async Task Session_times_out_and_continues()
    {
        var t = new FakeTransport();
        t.Answers["POS?"] = "100";
        var got = new ConcurrentQueue<(QueryKey, string?)>();
        using var s = new AcmSession(t, () => new ProtocolSettings { TimeoutMs = 80 });
        s.Completed += (c, r) => got.Enqueue((c.Key, r));
        s.Start();
        s.Enqueue(new AcmCommand("STAT?", QueryKey.Stat));   // no answer
        s.Enqueue(new AcmCommand("POS?", QueryKey.Pos));
        await Until(() => got.Count == 2);
        Assert.Equal([(QueryKey.Stat, null), (QueryKey.Pos, "100")], got.ToArray());
    }

    [Fact]
    public async Task Session_reports_unsolicited_lines_and_faults()
    {
        var t = new FakeTransport();
        using var s = new AcmSession(t, () => new ProtocolSettings());
        string? unsolicited = null; Exception? fault = null;
        s.Unsolicited += l => unsolicited = l;
        s.Faulted += e => fault = e;
        s.Start();
        t.Inject("HELLO");
        Assert.Equal("HELLO", unsolicited);
        t.Fail = true;
        s.Enqueue(new AcmCommand("STAT?", QueryKey.Stat));
        await Until(() => fault != null);
        Assert.IsType<IOException>(fault);
    }

    [Fact]
    public void Controller_applies_replies()
    {
        var c = new AttenuatorController(() => new ProtocolSettings());
        c.Apply(QueryKey.Tra, "512");
        c.Apply(QueryKey.Egy, "2.66");
        c.Apply(QueryKey.Statr, "TRUE");
        c.Apply(QueryKey.Pos, "2400");
        Assert.Equal(51.2, c.Transmission);
        Assert.Equal("2.66", c.Energy);
        Assert.True(c.LoopActive);
        Assert.Equal(2400, c.Position);
    }

    [Fact]
    public async Task Controller_syncs_moves_and_reports_arrival()
    {
        var proto = new ProtocolSettings { PollMs = 100 };
        var t = new FakeTransport();
        t.Answers["STAT?"] = "READY"; t.Answers["POS?"] = "4000"; t.Answers["TRA?"] = "500";
        var logs = new ConcurrentQueue<LogEvent>();
        using var c = new AttenuatorController(() => proto);
        c.Logged += logs.Enqueue;
        Assert.Equal(ControlResult.NotConnected, c.MoveTo(1000));

        c.Connect(t);
        Assert.Equal(DeviceStatus.Sync, c.Status);
        await Until(() => c.Status == DeviceStatus.Ready && c.Position == 4000);
        Assert.Contains(logs, l => l.Key == "synced");

        // Clamped to the safety limit
        Assert.Equal(ControlResult.Ok, c.MoveTo(9999));
        Assert.Equal(8000, c.Target);
        await Until(() => t.Written.Contains("POS=8000\r"));
        Assert.False(c.Arrived);

        t.Answers["POS?"] = "8000";
        await Until(() => c.Arrived);
        Assert.Null(c.Target);
        Assert.Contains(logs, l => l.Key == "reached");

        t.Answers["STAT?"] = "BUSY";
        await Until(() => c.Status == DeviceStatus.Busy);
        Assert.Equal(ControlResult.Busy, c.MoveTo(2000));

        c.Disconnect();
        Assert.Equal(DeviceStatus.Off, c.Status);
    }

    [Fact]
    public async Task Controller_flags_no_response_after_three_missed_stat()
    {
        var t = new FakeTransport();
        using var c = new AttenuatorController(() => new ProtocolSettings { TimeoutMs = 50, PollMs = 100 });
        c.Connect(t);
        await Until(() => c.Status == DeviceStatus.NoResponse, 5000);
    }

    [Fact]
    public async Task Controller_disconnects_when_port_is_lost()
    {
        var t = new FakeTransport();
        t.Answers["STAT?"] = "READY";
        LogEvent? last = null;
        using var c = new AttenuatorController(() => new ProtocolSettings());
        c.Logged += e => last = e;
        c.Connect(t);
        t.Fail = true;
        await Until(() => !c.IsConnected);
        Assert.Equal("portLost", last?.Key);
    }

    [Fact]
    public async Task Demo_device_moves_to_target()
    {
        var proto = new ProtocolSettings { PollMs = 100 };
        using var demo = new DemoTransport(() => proto, () => (425, 8000), startPos: 4000, stepPerTick: 200, tickMs: 10);
        using var c = new AttenuatorController(() => proto);
        c.Connect(demo);
        await Until(() => c.Status == DeviceStatus.Ready && c.Position == 4000);
        c.MoveTo(1200);
        await Until(() => c.Arrived, 5000);
        Assert.Equal(1200, c.Position);
        Assert.Equal(1200, demo.Position);
    }

    [Fact]
    public void Xml_roundtrip()
    {
        var cfg = AppConfig.CreateDefault();
        cfg.Language = "vi"; cfg.Layout = 2;
        cfg.Protocol.PollMs = 750; cfg.Protocol.PosSet = "POS={v4}";
        cfg.Devices[1].Port = "COM7"; cfg.Devices[1].Name = "Line <B> & \"2\"";
        cfg.Devices[1].Presets.First(p => p.Key == "prod").Steps = 3500;
        cfg.Devices[2].LogOpen = false;

        var back = ConfigXml.Parse(ConfigXml.Serialize(cfg));
        Assert.Equal("vi", back.Language);
        Assert.Equal(2, back.Layout);
        Assert.Equal(750, back.Protocol.PollMs);
        Assert.Equal("POS={v4}", back.Protocol.PosSet);
        Assert.Equal("\\r", back.Protocol.Eol);
        Assert.Equal(3, back.Devices.Count);
        Assert.Equal("COM7", back.Devices[1].Port);
        Assert.Equal("Line <B> & \"2\"", back.Devices[1].Name);
        Assert.Equal(3500, back.Devices[1].PresetSteps("prod"));
        Assert.False(back.Devices[2].LogOpen);
    }

    [Fact]
    public void Xml_reads_web_example_config()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "config.example.xml");
        var cfg = ConfigXml.Load(path);
        Assert.Equal("en", cfg.Language);
        Assert.Equal(3, cfg.Layout);
        Assert.Equal(3, cfg.Devices.Count);
        Assert.Equal("LINE 2", cfg.Devices[1].Name);
        Assert.Equal(9600, cfg.Devices[0].Baud);
        Assert.Equal(8000, cfg.Devices[0].PresetSteps("max"));
        Assert.Equal(1200, cfg.Devices[0].PresetSteps("align"));
        Assert.Equal(400, cfg.Protocol.TimeoutMs);
        Assert.Equal("\r", cfg.Protocol.EolChars);
    }

    [Fact]
    public void Xml_rejects_garbage()
    {
        Assert.Throws<FormatException>(() => ConfigXml.Parse("<nope"));
        Assert.Throws<FormatException>(() => ConfigXml.Parse("<Other/>"));
    }

    [Fact]
    public void Languages_have_the_same_keys()
    {
        Assert.Empty(Strings.En.Keys.Except(Strings.Vi.Keys));
        Assert.Empty(Strings.Vi.Keys.Except(Strings.En.Keys));
        Assert.Equal("Đã đến vị trí 1200", Strings.Get("vi", "reached", 1200));
        Assert.Equal("Position reached: 1200", LogEvent.Loc(LogKind.Ok, "reached", 1200).Format("en"));
        Assert.Equal("X   (no pending command)", new LogEvent(LogKind.Rx, "X", "noPending").Format("en"));
    }
}
