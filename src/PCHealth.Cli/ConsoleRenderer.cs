using PCHealth.Core;

static class ConsoleRenderer
{
    const int LabelWidth = 30;

    public static void Print(CheckResult r)
    {
        Write($"=== {Scanner.Title(r.Name)} ===", ConsoleColor.Cyan);
        Console.WriteLine();

        foreach (var n in r.Notices) Warn(n);
        if (r.Notices.Count > 0) Console.WriteLine();

        foreach (var s in r.Sections)
        {
            Write($"  {s.Title}", s.Level is { } l ? Color(l) : ConsoleColor.White);
            foreach (var row in s.Rows)
            {
                if (row.Sub)
                {
                    Write($"      {row.Value}", row.Level is Level.Bad or Level.Warn ? Color(row.Level.Value) : ConsoleColor.DarkGray);
                    continue;
                }
                Console.Write($"    {Fmt.Trunc(row.Label, LabelWidth - 1).PadRight(LabelWidth)}");
                Write(row.Value, row.Level is { } rl ? Color(rl) : null);
            }
            if (s.CodeCaption is not null) Write($"    {s.CodeCaption}", ConsoleColor.DarkGray);
            foreach (var c in s.Code) Write($"    {c}", ConsoleColor.Gray);
            Console.WriteLine();
        }

        Console.Write($"  {L.T("Verdict", "Kesimpulan"),-LabelWidth - 2}");
        string label = LevelText.Label(r.Level);
        Write(string.Equals(label, r.Verdict, StringComparison.OrdinalIgnoreCase)
            ? label.ToUpper() : $"{label.ToUpper()} — {r.Verdict}", Color(r.Level));
        foreach (var a in r.Actions)
            Write($"  {"",-LabelWidth - 2}→ {a.Text}", Color(a.Level));
        Console.WriteLine();
    }

    public static void PrintSummary(List<CheckResult> results)
    {
        Write(L.T("=== Summary ===", "=== Ringkasan ==="), ConsoleColor.Cyan);
        foreach (var r in results)
        {
            Console.Write($"  {Scanner.Title(r.Name),-14}");
            string label = LevelText.Label(r.Level);
            Write(string.Equals(label, r.Verdict, StringComparison.OrdinalIgnoreCase) ? label : $"{label,-16}{r.Verdict}", Color(r.Level));
        }

        var s = Summary.Build(results);
        Console.WriteLine();
        Write($"  {s.Title}. {s.Detail}", Color(s.Level));
        foreach (var a in s.Actions)
            Write($"    → [{a.Category}] {a.Text}", Color(a.Level));
        Console.WriteLine();
    }

    public static void Warn(string text) => Write(text, ConsoleColor.Yellow);

    static void Write(string text, ConsoleColor? color)
    {
        if (color is ConsoleColor c) Console.ForegroundColor = c;
        Console.WriteLine(text);
        Console.ResetColor();
    }

    static ConsoleColor Color(Level l) => l switch
    {
        Level.Ok => ConsoleColor.Green,
        Level.Warn => ConsoleColor.Yellow,
        Level.Bad => ConsoleColor.Red,
        _ => ConsoleColor.DarkGray,
    };
}
