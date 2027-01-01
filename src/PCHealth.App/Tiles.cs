using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>Places tiles in rows of four parts; a wide tile takes two. In a narrow window there are two parts.</summary>
sealed class TileGrid : Panel
{
    public const double Gap = 14;
    const double Narrow = 600;
    readonly List<int> _spans = [];

    public void Add(UIElement tile, bool wide = false)
    {
        _spans.Add(wide ? 2 : 1);
        Children.Add(tile);
    }

    public static (Rect[] Places, double Height) Places(IReadOnlyList<int> spans, double width)
    {
        int parts = width < Narrow ? 2 : 4;
        double part = Math.Max(0, (width - Gap * (parts - 1)) / parts), height = Math.Clamp(part * 0.98, 170, 250);
        var places = new Rect[spans.Count];
        int column = 0, row = 0;
        for (int i = 0; i < places.Length; i++)
        {
            if (column + spans[i] > parts) (column, row) = (0, row + 1);
            places[i] = new Rect(column * (part + Gap), row * (height + Gap), part * spans[i] + Gap * (spans[i] - 1), height);
            column += spans[i];
        }
        return (places, (row + 1) * (height + Gap) - Gap);
    }

    protected override Size MeasureOverride(Size room)
    {
        var (places, height) = Places(_spans, room.Width);
        for (int i = 0; i < places.Length; i++) Children[i].Measure(places[i].Size);
        return new Size(room.Width, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var (places, _) = Places(_spans, size.Width);
        for (int i = 0; i < places.Length; i++) Children[i].Arrange(places[i]);
        return size;
    }
}

/// <summary>A ring that fills up with a value, and the number in the middle.</summary>
sealed class Gauge : FrameworkElement
{
    const double Open = 90; // degrees left open at the bottom
    static readonly DependencyProperty FillProperty =
        DependencyProperty.Register(nameof(Fill), typeof(double), typeof(Gauge), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly Typeface Font = new("Segoe UI Semibold");

    string _text = "–";
    double _goal;

    public Brush Color { get; set; } = Ui.Accent;
    double Fill { get => (double)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    /// <param name="fill">0 to 1.</param>
    /// <param name="delayMs">null: show it at once; otherwise the ring moves there after this delay.</param>
    public void Show(string text, double fill, int? delayMs)
    {
        if (text != _text) InvalidateVisual();
        _text = text;
        fill = Math.Clamp(fill, 0, 1);
        if (fill == _goal) return;
        _goal = fill;
        // Small steps show at once: following every degree smoothly would keep the PC busy all the time
        if (delayMs is not int wait || !Motion.On || Math.Abs(fill - Fill) < 0.04)
        {
            BeginAnimation(FillProperty, null);
            Fill = fill;
            return;
        }
        BeginAnimation(FillProperty, new DoubleAnimation(fill, TimeSpan.FromMilliseconds(700))
        {
            BeginTime = TimeSpan.FromMilliseconds(wait), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight), width = size * 0.1, r = (size - width) / 2;
        if (r <= 0) return;
        // The ring is open at the bottom, so its middle sits a little lower
        var c = new Point(ActualWidth / 2, ActualHeight / 2 + size * 0.04);
        Arc(Theme.P.CardBorder, 1);
        if (Fill > 0.004) Arc(Color, Fill);
        var text = new FormattedText(_text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, size * 0.25, Ui.Text, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(c.X - text.Width / 2, c.Y - text.Height / 2));

        void Arc(Brush brush, double part)
        {
            double start = 90 + Open / 2, sweep = (360 - Open) * part;
            Point At(double degrees) => new(c.X + r * Math.Cos(degrees * Math.PI / 180), c.Y + r * Math.Sin(degrees * Math.PI / 180));
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(At(start), false, false);
                s.ArcTo(At(start + sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }
            dc.DrawGeometry(null, new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        }
    }
}

/// <summary>Something floating over a slowly turning shape.</summary>
sealed class Stage : Grid
{
    public Stage(FrameworkElement actor, double size, Brush shape, double speed = 9, double drift = 3)
    {
        (Width, Height) = (size, size);
        var turn = new RotateTransform();
        var move = new TranslateTransform();
        Children.Add(new Path { Data = Blob.Shape(new Point(100, 100), 90, 0), Fill = shape, Stretch = Stretch.Uniform, RenderTransform = turn, RenderTransformOrigin = new Point(0.5, 0.5), CacheMode = Cache() });
        (actor.HorizontalAlignment, actor.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(new Border { Child = actor, RenderTransform = move, CacheMode = Cache() });
        Motion.Alive(this, t =>
        {
            turn.Angle = t * speed % 360;
            move.Y = Math.Sin(t * 1.5) * drift;
        });
    }

    // Kept as a picture: turning it costs next to nothing, drawing the shape again 25 times a second does
    static BitmapCache Cache() => new(2);

    /// <summary>A small status sign in the corner.</summary>
    public Stage With(Level? level, double size)
    {
        if (level is not Level l) return this;
        var sign = Ui.Icon(l, size);
        (sign.HorizontalAlignment, sign.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Bottom);
        Children.Add(sign);
        return this;
    }
}
