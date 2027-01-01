using System.Windows;
using System.Windows.Media;
using PCHealth.App;
using PCHealth.Core;

namespace PCHealth.Tests;

public class ThemeTests
{
    public static TheoryData<string> Names => [.. Prefs.Themes];

    [Fact]
    public void SameSixThemesAsNyaPad() =>
        Assert.Equal(["Midnight", "Black", "Ember", "Ocean", "Matcha", "Classic"], Prefs.Themes);

    [Fact]
    public void EveryNameHasItsOwnColors() =>
        Assert.Equal(Prefs.Themes.Length, Prefs.Themes.Select(n => Hex(Theme.Get(n).Bg)).Distinct().Count());

    [Fact]
    public void UnknownName_GivesMidnight() => Assert.Same(Theme.Get("Midnight"), Theme.Get("Disco"));

    [Theory, MemberData(nameof(Names))]
    public void WordsAreReadable(string name)
    {
        var p = Theme.Get(name);
        foreach (var back in new[] { p.Bg, p.SideBg, p.Card, p.BarBg })
        {
            Readable(p.Text, back, 4.5);
            Readable(p.Muted, back, 4.5);
            Readable(p.Accent, back, 4.5);
            Readable(p.Accent2, back, 4.5);
        }
        Readable(p.OnAccent, p.Accent, 4.5);
        Readable(p.Accent, p.NavSelected, 4.5);
        foreach (var (color, soft) in new[] { (p.Ok, p.OkSoft), (p.Warn, p.WarnSoft), (p.Bad, p.BadSoft), (p.Unknown, p.UnknownSoft) })
        {
            Readable(p.Text, soft, 4.5);
            Readable(p.Muted, soft, 4.5);
            Readable(p.Accent, soft, 3);
            Readable(color, soft, 3); // large titles
        }
    }

    static void Readable(Brush words, Brush back, double least)
    {
        double a = Light(words), b = Light(back), contrast = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        Assert.True(contrast >= least, $"{Hex(words)} on {Hex(back)}: {contrast:0.00}, needs {least}");
    }

    static double Light(Brush brush)
    {
        var c = ((SolidColorBrush)brush).Color;
        static double Part(byte v) => v / 255.0 is var x && x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
    }

    static string Hex(Brush b) => ((SolidColorBrush)b).Color.ToString();
}

public class TileGridTests
{
    [Fact]
    public void WideTileTakesTwoOfFourParts()
    {
        var (p, _) = TileGrid.Places([2, 1, 1, 1], 900);

        Assert.Equal(p[1].Width * 2 + TileGrid.Gap, p[0].Width, 3);
        Assert.Equal(900, p[2].Right, 3);
        Assert.Equal(0, p[3].X);
        Assert.Equal(p[0].Bottom + TileGrid.Gap, p[3].Y, 3);
    }

    [Fact]
    public void NarrowWindow_TwoPartsPerRow()
    {
        var (p, height) = TileGrid.Places([2, 1, 1], 500);

        Assert.Equal(500, p[0].Width, 3);
        Assert.Equal(p[1].Y, p[2].Y);
        Assert.Equal(p[2].Bottom, height, 3);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(900)]
    [InlineData(1700)]
    public void NothingOverlapsOrLeavesTheGrid(double width)
    {
        var (p, height) = TileGrid.Places([2, 1, 1, 1, 1, 1, 1], width);

        Assert.All(p, r => Assert.True(r.Left >= 0 && r.Right <= width + 0.01 && r.Bottom <= height + 0.01));
        for (int i = 0; i < p.Length; i++)
            for (int j = i + 1; j < p.Length; j++)
                Assert.False(Rect.Intersect(p[i], p[j]) is { IsEmpty: false, Width: > 0.01, Height: > 0.01 });
    }
}
