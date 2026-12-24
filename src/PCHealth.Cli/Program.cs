using PCHealth.Core;

// Options:
//   --days 30          event log range (default 7 days)
//   --lang en|id       language (default: the app's Settings choice, or English)
//   --dump-dir <path>  another minidump folder (default C:\Windows\Minidump)
//   --offline          don't check driver versions on vendor sites
//   --hardware         show the hardware specs only (like CPU-Z), then exit
Console.OutputEncoding = System.Text.Encoding.UTF8;

string? Arg(string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

L.Load(Arg("--lang"));
var options = new ScanOptions(
    Days: int.TryParse(Arg("--days"), out var d) && d > 0 ? d : 7,
    DumpDir: Arg("--dump-dir"),
    Online: !args.Contains("--offline"));

Console.WriteLine($"{AppInfo.Name} — {AppInfo.Author}");
Console.WriteLine();
if (args.Contains("--hardware"))
{
    foreach (var h in HardwareInfo.Read())
    {
        Console.WriteLine($"== {h.Title}: {h.Headline}");
        foreach (var row in h.Specs) Console.WriteLine(row.Sub ? $"   {row.Value}" : $"   {row.Label,-22} {row.Value}");
        Console.WriteLine();
    }
    return;
}

if (!Scanner.IsAdmin)
{
    ConsoleRenderer.Warn(L.T("Not running as administrator: CPU temperature, SMART, and BSOD data can't be read.", "Tidak berjalan sebagai administrator — suhu CPU, SMART, dan BSOD tidak akan terbaca."));
    Console.WriteLine();
}

var results = new List<CheckResult>();
foreach (var r in Scanner.RunAll(options))
{
    ConsoleRenderer.Print(r);
    results.Add(r);
}
ConsoleRenderer.PrintSummary(results);
SensorHub.Close();
