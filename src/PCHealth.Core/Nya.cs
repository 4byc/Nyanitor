namespace PCHealth.Core;

/// <summary>Moods of Janitor Nya, Nyanitor's mascot.</summary>
public enum Mood { Happy, Worried, Panic, Unsure, Busy }

/// <summary>
/// Janitor Nya: cousin of Nya the NerdCat (NyaLauncy), on PC cleaning duty.
/// Only the mood logic & lines live here; the picture is drawn by the app (NyaView).
/// </summary>
public static class Nya
{
    public static Mood MoodFor(Level? level, bool scanning) => scanning ? Mood.Busy : level switch
    {
        Level.Ok => Mood.Happy,
        Level.Warn => Mood.Worried,
        Level.Bad => Mood.Panic,
        _ => Mood.Unsure,
    };

    /// <summary>One line from Nya. <paramref name="seed"/> picks the variant (e.g. the scan time).</summary>
    public static string Say(Mood mood, int seed)
    {
        var lines = Lines(mood);
        return lines[(int)((uint)seed % (uint)lines.Length)];
    }

    static string[] Lines(Mood mood) => mood switch
    {
        Mood.Happy =>
        [
            L.T("All clean! Nothing for me to sweep today. Nya~", "Bersih semua! Hari ini nggak ada yang perlu disapu. Nya~"),
            L.T("Sparkling. I'll go nap on the warm GPU.", "Kinclong. Aku mau tidur siang di atas GPU yang hangat."),
            L.T("Your PC purrs happily.", "PC kamu mendengkur senang."),
        ],
        Mood.Worried =>
        [
            L.T("Hmm, a few dust bunnies here. Worth a look.", "Hmm, ada sedikit debu di sini. Coba dilihat ya."),
            L.T("Not broken, but I'm keeping one eye open.", "Belum rusak, tapi aku awasi dengan satu mata."),
        ],
        Mood.Panic =>
        [
            L.T("Nya!! Something needs fixing. Start with the list below.", "Nya!! Ada yang perlu dibereskan. Mulai dari daftar di bawah."),
            L.T("My whiskers are twitching. Let's fix the red ones first.", "Kumisku gemetar. Ayo bereskan yang merah dulu."),
        ],
        Mood.Busy =>
        [
            L.T("Sweeping through your PC… one moment.", "Lagi nyapu-nyapu isi PC kamu… sebentar ya."),
            L.T("Checking every corner. Don't step on the broom!", "Ngecek tiap sudut. Jangan injak sapunya!"),
        ],
        _ =>
        [
            L.T("I can't see everything from here. Run me as admin?", "Dari sini aku nggak bisa lihat semuanya. Jalankan aku sebagai admin?"),
            L.T("Some rooms are locked. I need the admin key.", "Beberapa ruangan terkunci. Aku butuh kunci admin."),
        ],
    };
}

/// <summary>Reads Janitor Nya's pixel art from assets/nya.txt: the [base] layer, then a mood layer.</summary>
public static class NyaArt
{
    public const int Size = 16;

    /// <summary>16 rows × 16 characters: . empty, o outline, w fur, g glasses, p cheeks.</summary>
    public static string[] Face(Mood mood, string source)
    {
        var layers = Parse(source);
        var face = Layer(layers, "base").Select(r => r.ToCharArray()).ToArray();
        var top = Layer(layers, mood.ToString().ToLowerInvariant());
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                if (top[y][x] != '.') face[y][x] = top[y][x];
        return face.Select(r => new string(r)).ToArray();
    }

    static Dictionary<string, List<string>> Parse(string source)
    {
        var layers = new Dictionary<string, List<string>>();
        List<string>? current = null;
        foreach (var raw in source.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith('[') && line.EndsWith(']')) layers[line[1..^1]] = current = [];
            else current?.Add(line);
        }
        return layers;
    }

    static List<string> Layer(Dictionary<string, List<string>> layers, string name)
    {
        if (!layers.TryGetValue(name, out var rows) || rows.Count != Size || rows.Any(r => r.Length != Size))
            throw new FormatException($"nya.txt: layer [{name}] must be {Size} rows of {Size} characters.");
        return rows;
    }
}
