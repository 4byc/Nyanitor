using PCHealth.Core;

namespace PCHealth.Tests;

public class HardwareInfoTests
{
    [Theory]
    [InlineData(34u, "DDR5")]
    [InlineData(26u, "DDR4")]
    [InlineData(24u, "DDR3")]
    [InlineData(35u, "LPDDR5")]
    public void MemoryType_KnownCodes(uint code, string expected) => Assert.Equal(expected, HardwareInfo.MemoryType(code));

    [Fact]
    public void MemoryType_UnknownIsNull() => Assert.Null(HardwareInfo.MemoryType(0));

    [Theory]
    [InlineData((ushort)4, (ushort)17, "NVMe SSD")]
    [InlineData((ushort)4, (ushort)11, "SATA SSD")]
    [InlineData((ushort)3, (ushort)11, "HDD")]
    [InlineData((ushort)4, (ushort)7, "USB")]
    [InlineData((ushort)0, (ushort)11, "SATA")]
    public void DiskKind_MapsMediaAndBus(ushort media, ushort bus, string expected) =>
        Assert.Equal(expected, HardwareInfo.DiskKind(media, bus));

    [Fact]
    public void Uptime_DaysHoursMinutes()
    {
        L.Use("en");
        Assert.Equal("3 d 4 h 5 min", HardwareInfo.Uptime(new TimeSpan(3, 4, 5, 0)));
        Assert.Equal("4 h 5 min", HardwareInfo.Uptime(new TimeSpan(0, 4, 5, 0)));
    }
}

public class SensorStatsTests
{
    static SensorReading R(string id, float? v) => new("cpu", id, SensorKind.Temperature, id, v);

    [Fact]
    public void TracksNowMinMaxAverage()
    {
        var s = new SensorStats();
        s.Add([R("t", 40)]);
        s.Add([R("t", 60)]);
        s.Add([R("t", 50)]);

        var t = Assert.Single(s.For("cpu"));
        Assert.Equal((50f, 40f, 60f, 50f), (t.Now, t.Min, t.Max, t.Avg));
    }

    [Fact]
    public void IgnoresNullAndNaNButShowsNowAsMissing()
    {
        var s = new SensorStats();
        s.Add([R("t", 40)]);
        s.Add([R("t", float.NaN)]);
        s.Add([R("t", null)]);

        var t = Assert.Single(s.For("cpu"));
        Assert.Null(t.Now);
        Assert.Equal((40f, 40f, 40f), (t.Min, t.Max, t.Avg));
    }

    [Fact]
    public void KeepsFirstSeenOrderAndSeparatesComponents()
    {
        var s = new SensorStats();
        s.Add([R("b", 1), R("a", 2), new SensorReading("gpu", "x", SensorKind.Load, "x", 3)]);

        Assert.Equal(["b", "a"], s.For("cpu").Select(x => x.Id));
        Assert.Single(s.For("gpu"));
        Assert.Empty(s.For("board"));
    }
}

public class UpdateCheckTests
{
    [Fact]
    public void Parse_ReadsTagAndPage()
    {
        var r = UpdateCheck.Parse("""{"tag_name":"v1.3.0","html_url":"https://github.com/4byc/Nyanitor/releases/tag/v1.3.0","draft":false}""");
        Assert.Equal((new Version(1, 3, 0), "https://github.com/4byc/Nyanitor/releases/tag/v1.3.0"), r);
    }

    [Theory]
    [InlineData("""{"tag_name":"1.4"}""")]
    [InlineData("""{"tag_name":"nightly","html_url":"https://github.com/x"}""")]
    [InlineData("not json")]
    [InlineData("""{"tag_name":"v2.0.0","html_url":"http://evil.example/"}""")]
    public void Parse_RejectsMissingOrBadData(string json) => Assert.Null(UpdateCheck.Parse(json));

    [Theory]
    [InlineData("1.2.0", "1.3.0", true)]
    [InlineData("1.3.0", "1.3.0", false)]
    [InlineData("1.3.0", "1.2.9", false)]
    [InlineData("?", "1.3.0", false)]
    public void IsNewer_ComparesVersions(string current, string latest, bool expected) =>
        Assert.Equal(expected, UpdateCheck.IsNewer(current, Version.Parse(latest)));
}

public class PrefsUpdateTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), "nyanitor-prefs-" + Guid.NewGuid().ToString("N") + ".json");
    public void Dispose() { if (File.Exists(_file)) File.Delete(_file); }

    [Fact]
    public void CheckUpdates_DefaultsOnAndRoundTrips()
    {
        File.WriteAllText(_file, "{\"Language\":\"en\",\"Theme\":\"Classic\"}");
        Assert.True(Prefs.Load(_file).CheckUpdates);

        Prefs.Save(_file, new Prefs.Data("en", "Classic", CheckUpdates: false));
        Assert.False(Prefs.Load(_file).CheckUpdates);
    }
}
