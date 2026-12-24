using PCHealth.Core;

namespace PCHealth.Tests;

public class SummaryTests
{
    static CheckResult Check(string name, Level level, params (Level, string)[] actions)
    {
        var r = new CheckResult { Name = name, Level = level, Verdict = "v" };
        foreach (var (l, t) in actions) r.Action(l, t);
        return r;
    }

    [Fact]
    public void Urgent_TakesOnlyWarnBad_BadFirst()
    {
        var s = Summary.Build([
            Check("Storage", Level.Warn, (Level.Warn, "watch crc"), (Level.Ok, "optional cleanup")),
            Check("BSOD", Level.Bad, (Level.Bad, "run verifier")),
        ]);

        var (top, _) = s.Urgent(3);

        Assert.Equal(["run verifier", "watch crc"], top.Select(a => a.Text));
    }

    [Fact]
    public void Urgent_CountsTheRestAsMore()
    {
        var s = Summary.Build([
            Check("Drivers", Level.Warn, (Level.Warn, "a"), (Level.Warn, "b"), (Level.Warn, "c"), (Level.Warn, "d"), (Level.Ok, "e")),
        ]);

        var (top, more) = s.Urgent(3);

        Assert.Equal(3, top.Count);
        Assert.Equal(2, more); // "d" (Warn) + "e" (Ok)
    }

    [Fact]
    public void Build_PointsToDetailsWhenProblemHasNoAction()
    {
        L.Use("en");
        var s = Summary.Build([Check("Event Log", Level.Bad), Check("Storage", Level.Warn, (Level.Warn, "watch crc"))]);

        var (top, _) = s.Urgent(3);

        Assert.Equal(2, top.Count);
        Assert.Equal(("Event Log", Level.Bad), (top[0].Category, top[0].Level));
        Assert.Contains("details", top[0].Text);
        Assert.Single(s.Actions, a => a.Category == "Storage"); // adds nothing when a suggestion already exists
    }

    [Fact]
    public void Urgent_EmptyWhenHealthy()
    {
        var s = Summary.Build([Check("Temperature", Level.Ok, (Level.Ok, "optional"))]);

        var (top, more) = s.Urgent(3);

        Assert.Empty(top);
        Assert.Equal(1, more);
    }
}
