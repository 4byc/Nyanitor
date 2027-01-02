using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PCHealth.Core;

public record JournalEntry(DateTime Time, string Boot, bool Kernel, string Text);

/// <param name="Complete">false: this user may not see what the system wrote, so "nothing found" proves nothing.</param>
public record JournalRead(IReadOnlyList<JournalEntry> Entries, bool Available, bool Complete);

/// <summary>The system journal (systemd), warnings and worse.</summary>
public static class Journal
{
    public static JournalRead Read(int days, AdminData? admin)
    {
        if (admin?.Journal is { } text) return new(Parse(text), true, true);
        var o = Sys.Run("journalctl", ["--since", $"-{days} days", "-p", "warning", "-o", "json", "--output-fields=MESSAGE,_TRANSPORT,SYSLOG_IDENTIFIER", "-n", "20000", "--no-pager"], 40_000);
        if (o is null) return new([], false, false);
        // journalctl explains it on the error stream when it leaves messages out
        bool hidden = o.Error.Contains("not seeing messages") || o.Error.Contains("insufficient permissions") || o.Error.Contains("No journal files");
        return new(Parse(o.Text), true, o.Exit == 0 && !hidden);
    }

    public static List<JournalEntry> Parse(string lines)
    {
        var list = new List<JournalEntry>();
        foreach (var line in lines.Split('\n'))
        {
            if (!line.StartsWith('{')) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var r = doc.RootElement;
                string S(string key) => r.TryGetProperty(key, out var v) ? Text(v) : "";
                if (!long.TryParse(S("__REALTIME_TIMESTAMP"), NumberStyles.None, CultureInfo.InvariantCulture, out var us)) continue;
                list.Add(new JournalEntry(DateTimeOffset.FromUnixTimeMilliseconds(us / 1000).LocalDateTime, S("_BOOT_ID"), S("_TRANSPORT") == "kernel", S("MESSAGE")));
            }
            catch (JsonException) { } // the last line can be cut off
        }
        return list;
    }

    // Text that isn't plain UTF-8 comes as a list of bytes
    static string Text(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString()!,
        JsonValueKind.Array when v.EnumerateArray().All(b => b.ValueKind == JsonValueKind.Number) => Encoding.UTF8.GetString([.. v.EnumerateArray().Select(b => (byte)b.GetInt32())]),
        JsonValueKind.Array when v.GetArrayLength() > 0 => Text(v[0]),
        _ => "",
    };
}
