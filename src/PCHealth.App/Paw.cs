using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace PCHealth.App;

/// <summary>
/// Nya's paw, in the same pixel style as Nya herself, for the Scan button.
/// While a scan runs the paw kneads (presses left, right, left… like a cat "making biscuits");
/// when the scan ends it gives one small pop. Windows' "animation effects" off = no movement.
/// </summary>
static class Paw
{
    // 10 × 8 pixels: two top toes, two side toes, the big pad
    static readonly string[] Pixels =
    [
        "..##..##..",
        "..##..##..",
        "##......##",
        "##..##..##",
        "...####...",
        "..######..",
        "..######..",
        "...####...",
    ];

    public static Path Create(double width)
    {
        var g = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (int y = 0; y < Pixels.Length; y++)
            for (int x = 0; x < Pixels[y].Length; x++)
                if (Pixels[y][x] == '#') g.Children.Add(new RectangleGeometry(new Rect(x, y, 1.02, 1.02)));
        g.Freeze();

        var t = new TransformGroup();
        t.Children.Add(new ScaleTransform());
        t.Children.Add(new RotateTransform());
        t.Children.Add(new TranslateTransform());
        return new Path
        {
            Data = g, Stretch = Stretch.Uniform, Width = width, Height = width * Pixels.Length / Pixels[0].Length,
            SnapsToDevicePixels = true, VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = t, RenderTransformOrigin = new Point(0.5, 0.85),
        };
    }

    static (ScaleTransform S, RotateTransform R, TranslateTransform T) Parts(Path paw)
    {
        var g = (TransformGroup)paw.RenderTransform;
        return ((ScaleTransform)g.Children[0], (RotateTransform)g.Children[1], (TranslateTransform)g.Children[2]);
    }

    static bool Motion => SystemParameters.ClientAreaAnimation;

    /// <summary>Kneading loop: a press every half second, leaning left then right.</summary>
    public static void Knead(Path paw)
    {
        if (!Motion) return;
        var (s, r, t) = Parts(paw);
        var press = TimeSpan.FromMilliseconds(500);
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };

        DoubleAnimationUsingKeyFrames Keys(TimeSpan length, params (double At, double Value)[] keys)
        {
            var a = new DoubleAnimationUsingKeyFrames { Duration = length, RepeatBehavior = RepeatBehavior.Forever };
            foreach (var (at, value) in keys)
                a.KeyFrames.Add(new EasingDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(length.TotalMilliseconds * at)), ease));
            return a;
        }

        // Squash on the press, stretch a little on the way up
        s.BeginAnimation(ScaleTransform.ScaleYProperty, Keys(press, (0, 1), (0.35, 0.78), (0.7, 1.08), (1, 1)));
        s.BeginAnimation(ScaleTransform.ScaleXProperty, Keys(press, (0, 1), (0.35, 1.14), (0.7, 0.95), (1, 1)));
        t.BeginAnimation(TranslateTransform.YProperty, Keys(press, (0, 0), (0.35, 1.5), (0.7, -1.5), (1, 0)));
        // Lean left on one press, right on the next
        r.BeginAnimation(RotateTransform.AngleProperty, Keys(press * 2, (0, -12), (0.5, 12), (1, -12)));
    }

    /// <summary>Stop kneading; with done = true, one happy pop (scan finished).</summary>
    public static void Stop(Path paw, bool done)
    {
        var (s, r, t) = Parts(paw);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        s.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        r.BeginAnimation(RotateTransform.AngleProperty, null);
        t.BeginAnimation(TranslateTransform.YProperty, null);
        if (!done || !Motion) return;
        var pop = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(420) };
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.35, KeyTime.FromPercent(0.4), new BackEase { EasingMode = EasingMode.EaseOut }));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), new SineEase()));
        s.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }
}
