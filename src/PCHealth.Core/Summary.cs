namespace PCHealth.Core;

public record SummaryAction(string Category, Level Level, string Text);

/// <summary>The final verdict from every check. Used by both the GUI and the CLI so they agree.</summary>
public record Summary(Level Level, string Title, string Detail, List<SummaryAction> Actions)
{
    public static Summary Build(IReadOnlyCollection<CheckResult> results)
    {
        string Names(Level l) => string.Join(", ", results.Where(r => r.Level == l).Select(r => Scanner.Title(r.Name)));
        string bad = Names(Level.Bad), warn = Names(Level.Warn), unknown = Names(Level.Unknown);

        // Real problems always win. But "healthy" is only allowed when every category could be read.
        var level = bad != "" ? Level.Bad
            : warn != "" ? Level.Warn
            : unknown != "" || results.Count == 0 ? Level.Unknown
            : Level.Ok;

        string title = level switch
        {
            Level.Ok => L.T("Your PC is healthy", "PC kamu sehat"),
            Level.Warn => L.T("Some things to watch", "Ada yang perlu dipantau"),
            Level.Bad => L.T("Problems need your attention", "Ada masalah yang perlu ditangani"),
            _ => L.T("Not enough data yet", "Belum bisa disimpulkan"),
        };

        var parts = new List<string>();
        if (bad != "") parts.Add(L.T($"Problem: {bad}.", $"Bermasalah: {bad}."));
        if (warn != "") parts.Add(L.T($"Watch: {warn}.", $"Perlu dipantau: {warn}."));
        if (unknown != "") parts.Add(L.T($"Not readable: {unknown}.", $"Tidak terbaca: {unknown}."));
        if (parts.Count == 0) parts.Add(L.T("All checks passed.", "Semua pemeriksaan hijau."));

        // A yellow/red category without a suggestion must still appear in "what to do"
        IEnumerable<SummaryAction> For(CheckResult r) =>
            r.Level is Level.Warn or Level.Bad && !r.Actions.Any(a => a.Level is Level.Warn or Level.Bad)
                ? r.Actions.Select(a => new SummaryAction(Scanner.Title(r.Name), a.Level, a.Text))
                       .Prepend(new SummaryAction(Scanner.Title(r.Name), r.Level,
                           L.T($"{r.Verdict}. Open the details to see what happened.", $"{r.Verdict}. Buka detailnya untuk melihat apa yang terjadi.")))
                : r.Actions.Select(a => new SummaryAction(Scanner.Title(r.Name), a.Level, a.Text));

        // Most urgent on top; optional suggestions (Ok) at the bottom
        var actions = results
            .SelectMany(For)
            .OrderByDescending(a => a.Level == Level.Unknown ? -1 : (int)a.Level)
            .ToList();

        return new Summary(level, title, string.Join(" ", parts), actions);
    }

    /// <summary>Urgent suggestions (Bad, then Warn), at most <paramref name="max"/>; More = the remaining suggestions, optional ones included.</summary>
    public (List<SummaryAction> Top, int More) Urgent(int max)
    {
        var top = Actions.Where(a => a.Level is Level.Warn or Level.Bad).Take(max).ToList();
        return (top, Actions.Count - top.Count);
    }
}
