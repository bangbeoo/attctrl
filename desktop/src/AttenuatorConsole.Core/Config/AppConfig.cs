using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using AttenuatorConsole.Core.Localization;
using AttenuatorConsole.Core.Protocol;

namespace AttenuatorConsole.Core.Config;

public sealed class PresetConfig
{
    public required string Key { get; init; }       // max | prod | align
    public required string Name { get; init; }      // Maximum | Production | Alignment
    public int Steps { get; set; }

    public static readonly IReadOnlyList<(string Key, string Name, int Steps)> Defaults =
        [("max", "Maximum", 8000), ("prod", "Production", 4000), ("align", "Alignment", 1200)];
}

public sealed class DeviceConfig
{
    public string Name { get; set; } = "LINE 1";
    /// <summary>COM port name, e.g. "COM3" ("" = not chosen).</summary>
    public string Port { get; set; } = "";
    public int Baud { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public string Parity { get; set; } = "none";       // none | even | odd
    public int StopBits { get; set; } = 1;
    public string FlowControl { get; set; } = "none";  // none | hardware
    public int MinPos { get; set; } = 425;
    public int MaxPos { get; set; } = 8000;
    public int StepWidth { get; set; } = 100;
    public bool LogOpen { get; set; } = true;
    public List<PresetConfig> Presets { get; } =
        PresetConfig.Defaults.Select(d => new PresetConfig { Key = d.Key, Name = d.Name, Steps = d.Steps }).ToList();

    public int PresetSteps(string key) => Presets.FirstOrDefault(p => p.Key == key)?.Steps ?? 0;
}

public sealed class AppConfig
{
    public const int SchemaVersion = 5;
    public string Language { get; set; } = Strings.English;
    /// <summary>Panels per row: 1, 2, 3 or 4.</summary>
    public int Layout { get; set; } = 3;
    public ProtocolSettings Protocol { get; set; } = new();
    public List<DeviceConfig> Devices { get; } = [];

    public static AppConfig CreateDefault()
    {
        var c = new AppConfig();
        for (int i = 1; i <= 3; i++) c.Devices.Add(new DeviceConfig { Name = $"LINE {i}" });
        return c;
    }
}

/// <summary>Reads/writes the XML format shared with the web version (schema version 5).</summary>
public static class ConfigXml
{
    private static string Tag(string field) => char.ToUpperInvariant(field[0]) + field[1..];
    private static string S(int v) => v.ToString(CultureInfo.InvariantCulture);

    public static string Serialize(AppConfig c)
    {
        var proto = new XElement("Protocol",
            ProtocolSettings.FieldNames.Select(f => new XElement(Tag(f), c.Protocol.Get(f))));
        var root = new XElement("AttenuatorConsoleConfig",
            new XAttribute("version", AppConfig.SchemaVersion),
            new XAttribute("language", c.Language),
            new XAttribute("layout", c.Layout),
            new XAttribute("saved", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)),
            proto,
            c.Devices.Select(d => new XElement("Device",
                new XAttribute("name", d.Name), new XAttribute("port", d.Port), new XAttribute("baud", d.Baud),
                new XAttribute("dataBits", d.DataBits), new XAttribute("parity", d.Parity), new XAttribute("stopBits", d.StopBits),
                new XAttribute("flowControl", d.FlowControl), new XAttribute("minPos", d.MinPos), new XAttribute("maxPos", d.MaxPos),
                new XAttribute("stepWidth", d.StepWidth), new XAttribute("logOpen", d.LogOpen ? "true" : "false"),
                d.Presets.Select(p => new XElement("Preset",
                    new XAttribute("key", p.Key), new XAttribute("name", p.Name), new XAttribute("steps", S(p.Steps)))))));
        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
        using var sw = new Utf8StringWriter();
        using (var xw = XmlWriter.Create(sw, new XmlWriterSettings { Indent = true, IndentChars = "  ", NewLineChars = "\n" }))
            doc.Save(xw);
        return sw.ToString() + "\n";
    }

    /// <summary>Parse an XML config. Throws <see cref="FormatException"/> on invalid XML or root element.</summary>
    public static AppConfig Parse(string xml)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (XmlException ex) { throw new FormatException(ex.Message, ex); }
        var r = doc.Root!;
        if (r.Name.LocalName != "AttenuatorConsoleConfig") throw new FormatException("Root element must be <AttenuatorConsoleConfig>.");

        var c = new AppConfig
        {
            Language = Strings.Normalize((string?)r.Attribute("language")),
            Layout = Math.Clamp(Int(r, "layout", 3), 1, 4),
        };
        if (r.Element("Protocol") is { } pr)
            foreach (var f in ProtocolSettings.FieldNames)
                if (pr.Element(Tag(f)) is { } n) c.Protocol.TrySet(f, n.Value);

        foreach (var n in r.Elements("Device"))
        {
            var d = new DeviceConfig
            {
                Name = (string?)n.Attribute("name") ?? $"LINE {c.Devices.Count + 1}",
                Port = (string?)n.Attribute("port") ?? "",
                Baud = Int(n, "baud", 9600),
                DataBits = Int(n, "dataBits", 8),
                Parity = (string?)n.Attribute("parity") ?? "none",
                StopBits = Int(n, "stopBits", 1),
                FlowControl = (string?)n.Attribute("flowControl") ?? "none",
                MinPos = Int(n, "minPos", 425),
                MaxPos = Int(n, "maxPos", 8000),
                StepWidth = Int(n, "stepWidth", 100),
                LogOpen = (string?)n.Attribute("logOpen") != "false",
            };
            foreach (var p in n.Elements("Preset"))
            {
                var key = (string?)p.Attribute("key");
                var target = d.Presets.FirstOrDefault(x => x.Key == key);
                if (target != null) target.Steps = Int(p, "steps", target.Steps);
            }
            c.Devices.Add(d);
        }
        return c;
    }

    public static AppConfig Load(string path) => Parse(File.ReadAllText(path));

    public static void Save(AppConfig c, string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(c), new System.Text.UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    private static int Int(XElement e, string attr, int def) =>
        double.TryParse((string?)e.Attribute(attr), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? (int)Math.Round(v) : def;

    private sealed class Utf8StringWriter : StringWriter
    {
        public override System.Text.Encoding Encoding => new System.Text.UTF8Encoding(false);
    }
}
