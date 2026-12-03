using System.Globalization;

namespace AttenuatorConsole.Core.Protocol;

/// <summary>Which value a query command returns (replies carry no prefix, so the key is tracked per command).</summary>
public enum QueryKey { None, Stat, Pos, Tra, Egy, Ref, Ave, Cyc, Statr }

/// <summary>One command line to send. <see cref="NoReply"/> commands (POS=, HOME) are not answered by the ACM.</summary>
public sealed record AcmCommand(string Text, QueryKey Key = QueryKey.None, bool NoReply = false, bool Quiet = false);

/// <summary>ACM command set and timing. Shared by all attenuators; editable in the Protocol dialog and saved in XML.</summary>
public sealed class ProtocolSettings
{
    /// <summary>Field order and label keys, used by the Protocol dialog and the XML (&lt;Protocol&gt; child element = PascalCase name).</summary>
    public static readonly IReadOnlyList<string> FieldNames =
        ["eol", "pollMs", "slowPollMs", "timeoutMs", "statQ", "posQ", "traQ", "egyQ", "refQ", "aveQ", "cycQ", "statrQ", "posSet", "home"];

    public string Eol { get; set; } = "\\r";          // escaped form, as typed by the user
    public int PollMs { get; set; } = 500;
    public int SlowPollMs { get; set; } = 2000;
    public int TimeoutMs { get; set; } = 400;
    public string StatQ { get; set; } = "STAT?";
    public string PosQ { get; set; } = "POS?";
    public string TraQ { get; set; } = "TRA?";
    public string EgyQ { get; set; } = "EGY?";
    public string RefQ { get; set; } = "REF?";
    public string AveQ { get; set; } = "AVE?";
    public string CycQ { get; set; } = "CYC?";
    public string StatrQ { get; set; } = "STATR?";
    public string PosSet { get; set; } = "POS={v}";
    public string Home { get; set; } = "HOME";

    /// <summary>Line terminator with \r / \n escapes resolved.</summary>
    public string EolChars => Unescape(Eol);

    public static string Unescape(string s) => s.Replace("\\r", "\r").Replace("\\n", "\n");
    public static string Visible(string s) => s.Replace("\r", "<CR>").Replace("\n", "<LF>");

    public ProtocolSettings Clone() => (ProtocolSettings)MemberwiseClone();

    public string QueryFor(QueryKey key) => key switch
    {
        QueryKey.Stat => StatQ, QueryKey.Pos => PosQ, QueryKey.Tra => TraQ, QueryKey.Egy => EgyQ,
        QueryKey.Ref => RefQ, QueryKey.Ave => AveQ, QueryKey.Cyc => CycQ, QueryKey.Statr => StatrQ,
        _ => "",
    };

    /// <summary>Find which query a free-typed command is (so its reply updates the UI too).</summary>
    public QueryKey KeyOf(string text)
    {
        foreach (var k in Enum.GetValues<QueryKey>())
            if (k != QueryKey.None && QueryFor(k) == text) return k;
        return QueryKey.None;
    }

    /// <summary>Fill a template: {v} = value, {v4} = value padded to 4 digits.</summary>
    public static string Fill(string template, int value) =>
        template.Replace("{v4}", value.ToString("D4", CultureInfo.InvariantCulture))
                .Replace("{v}", value.ToString(CultureInfo.InvariantCulture));

    public string Get(string field) => field switch
    {
        "eol" => Eol, "pollMs" => PollMs.ToString(CultureInfo.InvariantCulture),
        "slowPollMs" => SlowPollMs.ToString(CultureInfo.InvariantCulture), "timeoutMs" => TimeoutMs.ToString(CultureInfo.InvariantCulture),
        "statQ" => StatQ, "posQ" => PosQ, "traQ" => TraQ, "egyQ" => EgyQ, "refQ" => RefQ, "aveQ" => AveQ,
        "cycQ" => CycQ, "statrQ" => StatrQ, "posSet" => PosSet, "home" => Home,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field),
    };

    /// <summary>Set a field from text. Returns false if a numeric field is not a valid positive number.</summary>
    public bool TrySet(string field, string value)
    {
        int n;
        switch (field)
        {
            case "eol": Eol = value; return true;
            case "pollMs": if (!TryMs(value, 100, out n)) return false; PollMs = n; return true;
            case "slowPollMs": if (!TryMs(value, 200, out n)) return false; SlowPollMs = n; return true;
            case "timeoutMs": if (!TryMs(value, 50, out n)) return false; TimeoutMs = n; return true;
            case "statQ": StatQ = value; return true;
            case "posQ": PosQ = value; return true;
            case "traQ": TraQ = value; return true;
            case "egyQ": EgyQ = value; return true;
            case "refQ": RefQ = value; return true;
            case "aveQ": AveQ = value; return true;
            case "cycQ": CycQ = value; return true;
            case "statrQ": StatrQ = value; return true;
            case "posSet": PosSet = value; return true;
            case "home": Home = value; return true;
            default: return false;
        }

        static bool TryMs(string v, int min, out int ms) =>
            int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ms) && ms >= min;
    }
}
