namespace PCHealth.Core;

/// <summary>Green/yellow/red status; Unknown = the data couldn't be read (e.g. not admin).</summary>
public enum Level { Ok, Warn, Bad, Unknown }

public record Finding(Level Level, string Text);

/// <summary>One label–value row. Sub = a note line (gray, indented).</summary>
public record Row(string Label, string Value, Level? Level = null, bool Sub = false);

public class Section
{
    public required string Title { get; init; }
    public Level? Level { get; set; }
    public List<Row> Rows { get; } = [];

    /// <summary>Copyable monospace text, e.g. a pnputil command.</summary>
    public List<string> Code { get; } = [];
    public string? CodeCaption { get; set; }

    public Section Add(string label, string value, Level? level = null)
    {
        Rows.Add(new Row(label, value, level));
        return this;
    }

    public Section Sub(string text, Level? level = null)
    {
        Rows.Add(new Row("", text, level, Sub: true));
        return this;
    }
}

public class CheckResult
{
    public required string Name { get; init; }
    public Level Level { get; set; } = Level.Unknown;

    /// <summary>Short verdict, e.g. L.T("Watch", "Perlu dipantau").</summary>
    public string Verdict { get; set; } = "";

    /// <summary>Key numbers for the overview card, e.g. "CPU 62 °C".</summary>
    public List<string> Highlights { get; } = [];

    public List<Finding> Findings { get; } = [];
    public List<Finding> Actions { get; } = [];
    public List<Section> Sections { get; } = [];

    /// <summary>A problem reading the data (not a PC problem), e.g. "needs admin".</summary>
    public List<string> Notices { get; } = [];

    public TimeSpan Duration { get; set; }

    public void Finding(Level level, string text) => Findings.Add(new(level, text));
    public void Action(Level level, string text)
    {
        if (!Actions.Any(a => a.Text == text)) Actions.Add(new(level, text));
    }

    /// <summary>The worst status in a list of findings (Ok if empty).</summary>
    public Level WorstFinding() =>
        Findings.Count == 0 ? Level.Ok : Findings.Max(f => f.Level == Level.Unknown ? Level.Ok : f.Level);
}

public static class LevelText
{
    public static string Label(Level l) => l switch
    {
        Level.Ok => L.T("Healthy", "Sehat"),
        Level.Warn => L.T("Watch", "Perlu dipantau"),
        Level.Bad => L.T("Problem", "Bermasalah"),
        _ => L.T("Not readable", "Tidak terbaca"),
    };

    public static Level Max(Level a, Level b)
    {
        // Unknown must never hide a real finding
        if (a == Level.Unknown) return b;
        if (b == Level.Unknown) return a;
        return a > b ? a : b;
    }
}

public static class Fmt
{
    const double GiB = 1024d * 1024 * 1024;

    public static string Bytes(double bytes)
    {
        double gb = bytes / GiB;
        return gb >= 1024 ? $"{gb / 1024:0.00} TB" : $"{gb:0.#} GB";
    }

    public static string GiBytes(ulong gb) => Bytes(gb * GiB);

    public static string Trunc(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
}
