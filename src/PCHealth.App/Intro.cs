using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>A wavy round shape, like a flower.</summary>
static class Blob
{
    public static Geometry Shape(Point center, double radius, double turn, int waves = 9, double depth = 0.1)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            const int Steps = 144;
            for (int i = 0; i < Steps; i++)
            {
                double a = Math.PI * 2 * i / Steps, r = radius * (1 + depth * Math.Cos(waves * a));
                var p = new Point(center.X + r * Math.Cos(a + turn), center.Y + r * Math.Sin(a + turn));
                if (i == 0) c.BeginFigure(p, true, true);
                else c.LineTo(p, false, true);
            }
        }
        g.Freeze();
        return g;
    }
}

/// <summary>
/// Plays once when the window opens: four PC parts dance around Nya, then the window opens through a wavy hole.
/// The scan already runs underneath. A click skips it.
/// </summary>
sealed class Intro : Grid
{
    /// <summary>When the page below starts to show.</summary>
    public const int RevealMs = 950;
    const double Reveal = RevealMs / 1000.0, End = Reveal + 0.75, NyaSize = 112;

    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly FrameworkElement _nya = NyaView.Face(Mood.Happy, NyaSize);
    readonly ScaleTransform _scale = new(0, 0);
    readonly TranslateTransform _move = new();
    readonly Geometry[] _parts = [.. new[] { "cpu", "memory", "disk", "gpu" }.Select(k => PartIcon.Create(k, 24, Ui.Text).Data)];
    readonly Point _logo;
    readonly double _logoSize;
    readonly Action _done;

    /// <param name="logo">Middle of the logo in the sidebar: Nya jumps there at the end.</param>
    public Intro(Point logo, double logoSize, Action done)
    {
        (_logo, _logoSize, _done) = (logo, logoSize, done);
        ClipToBounds = true;
        _nya.RenderTransformOrigin = new Point(0.5, 0.5);
        _nya.RenderTransform = new TransformGroup { Children = { _scale, _move } };
        (_nya.HorizontalAlignment, _nya.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(_nya);
        MouseLeftButtonDown += (_, _) => Finish();
        CompositionTarget.Rendering += Frame;
    }

    void Finish()
    {
        CompositionTarget.Rendering -= Frame;
        _done();
    }

    void Frame(object? sender, EventArgs e)
    {
        double t = _clock.Elapsed.TotalSeconds;
        if (t >= End)
        {
            Finish();
            return;
        }
        // Nya pops up, then jumps onto the logo in the sidebar
        double leave = In(t, Reveal, 0.45);
        _scale.ScaleX = _scale.ScaleY = Pop(In(t, 0.05, 0.45)) * (1 - leave * (1 - _logoSize / NyaSize));
        _move.X = leave * (_logo.X - ActualWidth / 2);
        _move.Y = leave * (_logo.Y - ActualHeight / 2) - Math.Sin(leave * Math.PI) * 60;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double t = _clock.Elapsed.TotalSeconds;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var all = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        double far = Math.Sqrt(center.X * center.X + center.Y * center.Y) * 1.2;
        double ring = Smooth(In(t, Reveal - 0.12, 0.6)) * far, hole = Smooth(In(t, Reveal, 0.7)) * far;

        // The dark color gives way to a lighter ring, and that to the window
        Hollow(dc, Theme.P.AccentSoft, all, ring > 0 ? Blob.Shape(center, ring, t * 1.4) : null);
        if (ring > 0)
        {
            dc.PushClip(Blob.Shape(center, ring, t * 1.4));
            Hollow(dc, Theme.P.Accent, all, hole > 0 ? Blob.Shape(center, hole, -t * 1.1) : null);
            dc.Pop();
        }

        double gone = In(t, Reveal - 0.05, 0.4);
        if (gone >= 1) return;
        for (int i = 0; i < _parts.Length; i++)
        {
            double size = Pop(In(t, 0.28 + i * 0.07, 0.4)) * (1 - gone);
            if (size <= 0) continue;
            double angle = -Math.PI / 2 + i * Math.PI / 2 + Smooth(In(t, 0.3, 1.0)) * Math.PI * 1.5, away = 128 + gone * 220;
            var p = new Point(center.X + away * Math.Cos(angle), center.Y + away * Math.Sin(angle));
            dc.PushTransform(new ScaleTransform(size, size, p.X, p.Y));
            dc.DrawGeometry(Theme.P.Card, null, Blob.Shape(p, 32, t * 2 + i, waves: 7));
            var b = _parts[i].Bounds;
            double fit = 28 / Math.Max(b.Width, b.Height);
            dc.PushTransform(new MatrixTransform(fit, 0, 0, fit, p.X - (b.X + b.Width / 2) * fit, p.Y - (b.Y + b.Height / 2) * fit));
            dc.DrawGeometry(Theme.P.Accent, null, _parts[i]);
            dc.Pop();
            dc.Pop();
        }
    }

    static void Hollow(DrawingContext dc, Brush brush, Geometry all, Geometry? hole)
    {
        if (hole is null) dc.DrawGeometry(brush, null, all);
        else dc.DrawGeometry(brush, null, new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { all, hole } });
    }

    static double In(double t, double start, double length) => Math.Clamp((t - start) / length, 0, 1);
    static double Smooth(double x) => x * x * (3 - 2 * x);

    // Ends a little too large and comes back
    static double Pop(double x) => x <= 0 ? 0 : 1 + 2.7 * Math.Pow(x - 1, 3) + 1.7 * Math.Pow(x - 1, 2);
}

/// <summary>Opens a wavy hole in a picture of how the window looked, from where the mouse is.</summary>
sealed class Reveal : FrameworkElement
{
    const double Length = 0.75;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly ImageSource _before;
    readonly Point _from;
    readonly Action _done;

    public Reveal(ImageSource before, Point from, Action done)
    {
        (_before, _from, _done) = (before, from, done);
        (IsHitTestVisible, ClipToBounds) = (false, true);
        CompositionTarget.Rendering += Frame;
    }

    void Frame(object? sender, EventArgs e)
    {
        InvalidateVisual();
        if (_clock.Elapsed.TotalSeconds < Length) return;
        CompositionTarget.Rendering -= Frame;
        _done();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double t = Math.Min(_clock.Elapsed.TotalSeconds / Length, 1);
        var all = new Rect(0, 0, ActualWidth, ActualHeight);
        double size = t * t * (3 - 2 * t) * Math.Sqrt(ActualWidth * ActualWidth + ActualHeight * ActualHeight) * 1.15;
        dc.PushClip(new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { new RectangleGeometry(all), Blob.Shape(_from, size + 1, t * 1.5) } });
        dc.DrawImage(_before, all);
        dc.Pop();
    }
}
