using PCHealth.Core;

namespace PCHealth.Tests;

public class NyaTests
{
    [Theory]
    [InlineData(Level.Ok, Mood.Happy)]
    [InlineData(Level.Warn, Mood.Worried)]
    [InlineData(Level.Bad, Mood.Panic)]
    [InlineData(Level.Unknown, Mood.Unsure)]
    public void MoodFor_MapsLevels(Level level, Mood expected) =>
        Assert.Equal(expected, Nya.MoodFor(level, scanning: false));

    [Fact]
    public void MoodFor_NoResultYet_IsUnsure() => Assert.Equal(Mood.Unsure, Nya.MoodFor(null, scanning: false));

    [Fact]
    public void MoodFor_Scanning_IsBusy() => Assert.Equal(Mood.Busy, Nya.MoodFor(Level.Bad, scanning: true));

    [Fact]
    public void Say_NonEmptyForEveryMoodBothLanguages()
    {
        foreach (var lang in new[] { "en", "id" })
        {
            L.Use(lang);
            foreach (var mood in Enum.GetValues<Mood>())
                for (int seed = 0; seed < 5; seed++)
                    Assert.False(string.IsNullOrWhiteSpace(Nya.Say(mood, seed)), $"{lang}/{mood}/{seed}");
        }
        L.Use("en");
    }
}

public class NyaArtTests
{
    static readonly string Source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "nya.txt"));

    [Fact]
    public void Face_EveryMoodIs16x16AndOnlyKnownColors()
    {
        foreach (var mood in Enum.GetValues<Mood>())
        {
            var face = NyaArt.Face(mood, Source);
            Assert.Equal(16, face.Length);
            Assert.All(face, row => Assert.Equal(16, row.Length));
            Assert.All(face, row => Assert.Matches("^[.owgp]+$", row));
        }
    }

    [Fact]
    public void Face_MoodsLookDifferent()
    {
        var faces = Enum.GetValues<Mood>().Select(m => string.Concat(NyaArt.Face(m, Source))).ToList();
        Assert.Equal(faces.Count, faces.Distinct().Count());
    }

    [Fact]
    public void Face_OverlayKeepsBaseWhereMoodIsEmpty()
    {
        var happy = NyaArt.Face(Mood.Happy, Source);
        Assert.Equal(".oo..........oo.", happy[0]); // ears from [base]
        Assert.Equal('p', happy[10][1]);            // cheeks from [happy]
    }

    [Fact]
    public void Face_BrokenSourceThrowsClearError() =>
        Assert.Throws<FormatException>(() => NyaArt.Face(Mood.Happy, "[base]\n.o.\n"));
}

public class PrefsTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), "nyanitor-prefs-" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose() { if (File.Exists(_file)) File.Delete(_file); }

    [Fact]
    public void Load_OldFileWithoutTheme_DefaultsMidnight()
    {
        File.WriteAllText(_file, "{\"Language\":\"id\"}");

        var p = Prefs.Load(_file);

        Assert.Equal(("id", "Midnight"), (p.Language, p.Theme));
    }

    [Fact]
    public void Load_MissingOrBrokenFile_GivesDefaults()
    {
        Assert.Equal(new Prefs.Data("en", "Midnight"), Prefs.Load(_file));
        File.WriteAllText(_file, "{ not json");
        Assert.Equal(new Prefs.Data("en", "Midnight"), Prefs.Load(_file));
    }

    [Fact]
    public void Load_UnknownTheme_FallsBackToMidnight()
    {
        File.WriteAllText(_file, "{\"Language\":\"en\",\"Theme\":\"Disco\"}");
        Assert.Equal("Midnight", Prefs.Load(_file).Theme);
    }

    [Fact]
    public void SaveLoad_RoundTrip()
    {
        Prefs.Save(_file, new Prefs.Data("id", "Classic"));
        Assert.Equal(new Prefs.Data("id", "Classic"), Prefs.Load(_file));
    }
}
