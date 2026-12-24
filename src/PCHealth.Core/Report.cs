using System.Net;
using System.Text;

namespace PCHealth.Core;

/// <summary>
/// One HTML file with everything Nyanitor found: the verdict, suggestions, every check, the hardware specs,
/// each drive's SMART table and the last speed/stress test results. Made to attach to a forum post or send
/// to a technician, so it leaves out what identifies the PC: no serial numbers or MAC addresses (never read),
/// and the Windows user name and PC name are replaced, as in the log.
/// It's a plain file with no scripts, opens in any browser, and nothing is uploaded.
/// </summary>
public static class Report
{
    public record Extras(IReadOnlyList<DriveReport> Drives, IReadOnlyList<BenchResult>? Bench, string? BenchDrive, string? Stress);

    public static string Html(Summary? summary, IReadOnlyCollection<CheckResult> results, IReadOnlyList<HwComponent>? hardware,
                              Extras extras, DateTime time, string user, string machine)
    {
        var sb = new StringBuilder();
        string E(string s) => WebUtility.HtmlEncode(Log.Scrub(s, user, machine));
        void H2(string s) => sb.Append("<h2>").Append(E(s)).Append("</h2>\n");
        void Rows(IEnumerable<Row> rows)
        {
            sb.Append("<table>");
            foreach (var r in rows)
                sb.Append(r.Sub ? "<tr class=sub><td></td><td>" : $"<tr><th>{E(r.Label)}</th><td class=\"{Css(r.Level)}\">").Append(E(r.Value)).Append("</td></tr>");
            sb.Append("</table>\n");
        }

        sb.Append("<!DOCTYPE html>\n<html lang=\"").Append(L.Code).Append("\"><head><meta charset=\"utf-8\">")
          .Append("<title>").Append(E($"{AppInfo.Name} report {time:yyyy-MM-dd HH:mm}")).Append("</title><style>")
          .Append("body{font-family:Segoe UI,system-ui,sans-serif;max-width:980px;margin:32px auto;padding:0 20px;color:#1e2329;line-height:1.45}")
          .Append("h1{margin:0}h2{margin-top:32px;border-bottom:2px solid #e5e7eb;padding-bottom:4px}h3{margin:20px 0 6px}")
          .Append("table{border-collapse:collapse;width:100%;margin:6px 0}th,td{text-align:left;padding:4px 10px 4px 0;border-bottom:1px solid #eef0f2;vertical-align:top}")
          .Append("th{font-weight:500;color:#5f6670;width:34%}tr.sub td{color:#5f6670;font-size:.92em;border:0}")
          .Append(".ok{color:#16794a}.warn{color:#946200;font-weight:600}.bad{color:#b3261e;font-weight:600}.unknown{color:#656c76}")
          .Append(".muted{color:#5f6670}.num td,.num th{text-align:right}.num td:nth-child(2),.num th:nth-child(2){text-align:left}")
          .Append("</style></head><body>\n");

        sb.Append("<h1>").Append(E(AppInfo.Name)).Append(" report</h1><p class=muted>")
          .Append(E(L.T($"Made {time:dd MMM yyyy HH:mm} with {AppInfo.Name} {AppInfo.Version}. Serial numbers, MAC addresses, your user name and PC name are not included.",
                        $"Dibuat {time:dd MMM yyyy HH:mm} dengan {AppInfo.Name} {AppInfo.Version}. Nomor seri, alamat MAC, nama user, dan nama PC tidak disertakan.")))
          .Append("</p>\n");

        if (summary is not null)
        {
            sb.Append($"<p class=\"{Css(summary.Level)}\" style=\"font-size:1.3em\">").Append(E(summary.Title)).Append("</p><p>").Append(E(summary.Detail)).Append("</p>\n");
            if (summary.Actions.Count > 0)
            {
                H2(L.T("What to do", "Yang perlu dilakukan"));
                sb.Append("<ul>");
                foreach (var a in summary.Actions) sb.Append($"<li class=\"{Css(a.Level)}\">").Append(E($"{a.Category}: {a.Text}")).Append("</li>");
                sb.Append("</ul>\n");
            }
        }

        if (hardware is { Count: > 0 })
        {
            H2("Hardware");
            foreach (var h in hardware)
            {
                sb.Append("<h3>").Append(E($"{h.Title}: {h.Headline}")).Append("</h3>");
                Rows(h.Specs);
            }
        }

        if (extras.Drives.Count > 0)
        {
            H2(L.T("Drive health (SMART)", "Kesehatan drive (SMART)"));
            foreach (var d in extras.Drives)
            {
                sb.Append("<h3>").Append(E($"Disk {d.Number} · {d.Kind} · {d.Model}")).Append("</h3>");
                var rows = new List<Row>();
                if (d.Health is int h) rows.Add(new(L.T("Health", "Kesehatan"), $"{h} %", DriveHealth.LevelOf(h)));
                if (d.Temperature is int t) rows.Add(new(L.T("Temperature", "Suhu"), $"{t} °C"));
                if (d.PowerOnHours > 0) rows.Add(new(L.T("Power-on time", "Jam pemakaian"), $"{d.PowerOnHours:N0} h"));
                if (d.WrittenGB is ulong w) rows.Add(new(L.T("Total written", "Total ditulis"), Fmt.GiBytes(w)));
                Rows(rows);
                if (d.Smart.Count > 0)
                {
                    sb.Append("<table class=num><tr><th>ID</th><th>").Append(E(L.T("Attribute", "Atribut")))
                      .Append("</th><th>").Append(E(L.T("Current", "Kini"))).Append("</th><th>").Append(E(L.T("Worst", "Terburuk")))
                      .Append("</th><th>").Append(E(L.T("Threshold", "Batas"))).Append("</th><th>Raw</th></tr>");
                    foreach (var s in d.Smart)
                        sb.Append($"<tr class=\"{Css(s.Level)}\"><td>").Append(E(s.Id)).Append("</td><td>").Append(E(s.Name)).Append("</td><td>")
                          .Append(s.Current?.ToString() ?? "–").Append("</td><td>").Append(s.Worst?.ToString() ?? "–").Append("</td><td>")
                          .Append(s.Threshold?.ToString() ?? "–").Append("</td><td>").Append(s.Raw.ToString("N0")).Append("</td></tr>");
                    sb.Append("</table>\n");
                }
            }
        }

        if (extras.Bench is { Count: > 0 } bench)
        {
            H2(L.T($"Drive speed test{(extras.BenchDrive is null ? "" : " · " + extras.BenchDrive)}", $"Tes kecepatan drive{(extras.BenchDrive is null ? "" : " · " + extras.BenchDrive)}"));
            sb.Append("<table class=num><tr><th>").Append(E(L.T("Test", "Tes"))).Append("</th><th></th><th>").Append(E(L.T("Read", "Baca")))
              .Append("</th><th>").Append(E(L.T("Write", "Tulis"))).Append("</th></tr>");
            foreach (var b in bench)
                sb.Append("<tr><td>").Append(E(b.Test.Name)).Append("</td><td></td><td>").Append($"{b.ReadMBps:N0} MB/s").Append("</td><td>").Append($"{b.WriteMBps:N0} MB/s").Append("</td></tr>");
            sb.Append("</table>\n");
        }

        if (extras.Stress is string stress)
        {
            H2(L.T("CPU stress test", "Stress test CPU"));
            sb.Append("<p>").Append(E(stress)).Append("</p>\n");
        }

        H2(L.T("Checks", "Pemeriksaan"));
        foreach (var r in results)
        {
            sb.Append($"<h3 class=\"{Css(r.Level)}\">").Append(E($"{Scanner.Title(r.Name)}: {r.Verdict}")).Append("</h3>");
            foreach (var n in r.Notices) sb.Append("<p class=muted>").Append(E(n)).Append("</p>");
            if (r.Findings.Count > 0)
            {
                sb.Append("<ul>");
                foreach (var f in r.Findings) sb.Append($"<li class=\"{Css(f.Level)}\">").Append(E(f.Text)).Append("</li>");
                sb.Append("</ul>");
            }
            foreach (var s in r.Sections)
            {
                sb.Append("<p><b>").Append(E(s.Title)).Append("</b></p>");
                Rows(s.Rows);
            }
        }

        sb.Append("</body></html>\n");
        return sb.ToString();
    }

    static string Css(Level? l) => l switch
    {
        Level.Ok => "ok",
        Level.Warn => "warn",
        Level.Bad => "bad",
        Level.Unknown => "unknown",
        _ => "",
    };
}
