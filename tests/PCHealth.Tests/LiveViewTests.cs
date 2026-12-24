using PCHealth.Core;

namespace PCHealth.Tests;

public class LiveViewTests
{
    static (string Chart, int[] Series)? Box(string kind) =>
        LiveMonitor.BoxChart(kind) is { } v ? (LiveMonitor.Charts[v.Chart].Key, v.Series) : null;

    [Fact]
    public void Cpu_BoxShowsCpuTemperatureOnly()
    {
        var (chart, series) = Box("cpu")!.Value;
        Assert.Equal("Temperature", chart);
        Assert.Equal([0], series);
    }

    [Fact]
    public void Gpu_BoxShowsGpuCoreTemperatureOnly()
    {
        var (chart, series) = Box("gpu")!.Value;
        Assert.Equal("Temperature", chart);
        Assert.Equal([1], series);
    }

    [Theory]
    [InlineData("memory", "Memory")]
    [InlineData("board", "Fans")]
    [InlineData("network", "Network")]
    [InlineData("storage", "Disk")]
    public void OtherParts_GetTheirChart(string kind, string chart) => Assert.Equal(chart, Box(kind)!.Value.Chart);

    // Disk speed is a total over all drives, so it would repeat (and mislead) in every drive's box
    [Theory]
    [InlineData("disk")]
    [InlineData("os")]
    [InlineData("something-new")]
    public void SomeParts_GetNoChart(string kind) => Assert.Null(LiveMonitor.BoxChart(kind));

    [Fact]
    public void EveryBoxChartPointsAtARealChartAndLine()
    {
        foreach (var kind in new[] { "cpu", "gpu", "memory", "board", "network", "storage" })
        {
            var v = LiveMonitor.BoxChart(kind)!;
            Assert.All(v.Series, s => Assert.InRange(s, 0, LiveMonitor.Charts[v.Chart].Series.Length - 1));
        }
    }
}
