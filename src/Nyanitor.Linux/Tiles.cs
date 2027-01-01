using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using PCHealth.Core;
using Path = Avalonia.Controls.Shapes.Path;

namespace Nyanitor.Linux;

/// <summary>Rows of four parts; a wide tile takes two. In a narrow window there are two parts.</summary>
sealed class TileGrid : Panel
{
    const double Gap = 14;
    readonly List<int> _spans = [];

    public void Add(Control tile, bool wide = false)
    {
        _spans.Add(wide ? 2 : 1);
        Children.Add(tile);
    }

    (Rect[] Places, double Height) Places(double width)
    {
        int parts = width < 600 ? 2 : 4;
        double part = Math.Max(0, (width - Gap * (parts - 1)) / parts), height = Math.Clamp(part * 0.98, 170, 250);
        var places = new Rect[_spans.Count];
        int column = 0, row = 0;
        for (int i = 0; i < places.Length; i++)
        {
            if (column + _spans[i] > parts) (column, row) = (0, row + 1);
            places[i] = new Rect(column * (part + Gap), row * (height + Gap), part * _spans[i] + Gap * (_spans[i] - 1), height);
            column += _spans[i];
        }
        return (places, (row + 1) * (height + Gap) - Gap);
    }

    protected override Size MeasureOverride(Size room)
    {
        double width = double.IsFinite(room.Width) ? room.Width : 900;
        var (places, height) = Places(width);
        for (int i = 0; i < places.Length; i++) Children[i].Measure(places[i].Size);
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var (places, _) = Places(size.Width);
        for (int i = 0; i < places.Length; i++) Children[i].Arrange(places[i]);
        return size;
    }
}

/// <summary>Cards in as many equal columns as fit.</summary>
sealed class CardGrid(double least) : Panel
{
    const double Gap = 14;

    (int Columns, double Width) Fit(double width)
    {
        int n = Math.Max(1, (int)((width + Gap) / (least + Gap)));
        return (n, (width - Gap * (n - 1)) / n);
    }

    protected override Size MeasureOverride(Size room)
    {
        var (n, w) = Fit(double.IsFinite(room.Width) ? room.Width : 900);
        foreach (var c in Children) c.Measure(new Size(w, double.PositiveInfinity));
        return new Size(n * (w + Gap) - Gap, Children.Chunk(n).Sum(r => r.Max(c => c.DesiredSize.Height) + Gap) - (Children.Count > 0 ? Gap : 0));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var (n, w) = Fit(size.Width);
        double y = 0;
        foreach (var row in Children.Chunk(n))
        {
            double h = row.Max(c => c.DesiredSize.Height);
            for (int i = 0; i < row.Length; i++) row[i].Arrange(new Rect(i * (w + Gap), y, w, h));
            y += h + Gap;
        }
        return size;
    }
}

/// <summary>A ring that fills up with a value, and the number in the middle.</summary>
sealed class Gauge : Control
{
    const double Open = 90; // degrees left open at the bottom
    static readonly StyledProperty<double> FillProperty = AvaloniaProperty.Register<Gauge, double>("Fill");
    string _text = "–";
    readonly Transitions? _slide;
    public IBrush Color { get; set; } = Look.P.Accent;

    static Gauge() => AffectsRender<Gauge>(FillProperty);

    public Gauge()
    {
        if (Motion.Allowed) _slide = [new DoubleTransition { Property = FillProperty, Duration = TimeSpan.FromMilliseconds(600), Easing = new CubicEaseOut() }];
    }

    /// <param name="fill">0 to 1.</param>
    public void Show(string text, double fill)
    {
        if (text != _text) InvalidateVisual();
        _text = text;
        fill = Math.Clamp(fill, 0, 1);
        // Small steps show at once: following every percent smoothly would keep the PC busy all the time
        Transitions = Math.Abs(fill - GetValue(FillProperty)) < 0.04 ? null : _slide;
        SetValue(FillProperty, fill);
    }

    public override void Render(DrawingContext dc)
    {
        double size = Math.Min(Bounds.Width, Bounds.Height), width = size * 0.1, r = (size - width) / 2;
        if (r <= 0) return;
        // The ring is open at the bottom, so its middle sits a little lower
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2 + size * 0.04);
        Arc(Look.P.CardBorder, 1);
        if (GetValue(FillProperty) is > 0.004 and var fill) Arc(Color, fill);
        var text = new FormattedText(_text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("fonts:Inter#Inter"), weight: FontWeight.SemiBold), size * 0.25, Look.P.Text);
        dc.DrawText(text, new Point(c.X - text.Width / 2, c.Y - text.Height / 2));

        void Arc(IBrush brush, double part)
        {
            double start = 90 + Open / 2, sweep = (360 - Open) * part;
            Point At(double d) => new(c.X + r * Math.Cos(d * Math.PI / 180), c.Y + r * Math.Sin(d * Math.PI / 180));
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(At(start), false);
                s.ArcTo(At(start + sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise);
                s.EndFigure(false);
            }
            dc.DrawGeometry(null, new Pen(brush, width, lineCap: PenLineCap.Round), g);
        }
    }
}

/// <summary>The last minute as small lines, without axes.</summary>
sealed class Spark : Control
{
    readonly Func<IReadOnlyList<LiveNow>> _samples;
    readonly (Func<LiveNow, float?> Read, IBrush Color)[] _lines;
    public Spark(Func<IReadOnlyList<LiveNow>> samples, params (Func<LiveNow, float?>, IBrush)[] lines) => (_samples, _lines) = (samples, lines);

    public override void Render(DrawingContext dc)
    {
        var all = _samples();
        double top = Math.Max(1, all.SelectMany(s => _lines.Select(l => l.Read(s) ?? 0)).DefaultIfEmpty(0).Max());
        dc.DrawLine(new Pen(Look.P.CardBorder, 1), new Point(0, Bounds.Height - 1), new Point(Bounds.Width, Bounds.Height - 1));
        foreach (var (read, color) in _lines)
        {
            Point? last = null;
            for (int i = 0; i < all.Count; i++)
            {
                if (read(all[i]) is not float v) { last = null; continue; }
                var p = new Point(Bounds.Width * (i + 60 - all.Count) / 59.0, (Bounds.Height - 4) * (1 - v / top) + 2);
                if (last is { } from) dc.DrawLine(new Pen(color, 2, lineCap: PenLineCap.Round), from, p);
                last = p;
            }
        }
    }
}

/// <summary>Something floating over a slowly turning wavy shape.</summary>
sealed class Stage : Panel
{
    public Stage(Control actor, double size, IBrush shape, double speed = 9, double drift = 3, bool always = false)
    {
        (Width, Height) = (size, size);
        var turn = new RotateTransform();
        var move = new TranslateTransform();
        Children.Add(new Path { Data = Blob(size / 2), Fill = shape, RenderTransform = turn, RenderTransformOrigin = RelativePoint.Center, Width = size, Height = size });
        (actor.HorizontalAlignment, actor.VerticalAlignment, actor.RenderTransform) = (HorizontalAlignment.Center, VerticalAlignment.Center, move);
        Children.Add(actor);
        double at = 0, before = 0;
        Motion.Alive(this, t =>
        {
            double step = t - before;
            before = t;
            if (!always && !(this.FindAncestorOfType<Tap>()?.IsPointerOver ?? false)) return; // small ones move under the mouse
            at += Math.Min(step, 0.2);
            turn.Angle = at * speed % 360;
            move.Y = Math.Sin(at * 1.5) * drift;
        });
    }

    public Stage With(Level? level, double size)
    {
        if (level is not { } l) return this;
        var sign = Ui.Icon(l, size);
        (sign.HorizontalAlignment, sign.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Bottom);
        Children.Add(sign);
        return this;
    }

    static StreamGeometry Blob(double radius)
    {
        var g = new StreamGeometry();
        using var s = g.Open();
        for (int i = 0; i < 144; i++)
        {
            double a = Math.PI * 2 * i / 144, r = radius * 0.91 * (1 + 0.1 * Math.Cos(9 * a));
            var p = new Point(radius + r * Math.Cos(a), radius + r * Math.Sin(a));
            if (i == 0) s.BeginFigure(p, true); else s.LineTo(p);
        }
        s.EndFigure(true);
        return g;
    }
}
