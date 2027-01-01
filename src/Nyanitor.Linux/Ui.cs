using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Styling;
using Avalonia.Threading;
using PCHealth.Core;
using Path = Avalonia.Controls.Shapes.Path;

namespace Nyanitor.Linux;

/// <summary>A flat button: gets lighter under the mouse, gives way when pressed, and shows a ring for the keyboard.</summary>
sealed class Tap : Button
{
    public static readonly StyledProperty<IBrush?> RingProperty = AvaloniaProperty.Register<Tap, IBrush?>(nameof(Ring));
    public IBrush? Ring { get => GetValue(RingProperty); set => SetValue(RingProperty, value); }

    readonly IBrush _rest = null!, _hover = null!;
    readonly double _grow;

    protected override Type StyleKeyOverride => typeof(Tap);

    public static Style FocusStyle() => new(x => x.OfType<Tap>().Class(":focus-visible")) { Setters = { new Setter(RingProperty, Brushes.White) } };

    public Tap(Control content, string name, Action click, IBrush? rest = null, IBrush? hover = null, double corner = 14, Thickness? padding = null, double grow = 1)
    {
        (_rest, _hover, _grow) = (rest ?? Brushes.Transparent, hover ?? Look.P.RowHover, grow);
        (Content, Background, CornerRadius, Padding) = (content, _rest, new CornerRadius(corner), padding ?? new Thickness(12, 8));
        (HorizontalContentAlignment, VerticalContentAlignment) = (HorizontalAlignment.Stretch, VerticalAlignment.Stretch);
        Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
        AutomationProperties.SetName(this, name);
        Click += (_, _) => click();
        Template = new FuncControlTemplate<Tap>((b, _) => new Panel
        {
            Children =
            {
                new Border
                {
                    [!Border.BackgroundProperty] = b[!BackgroundProperty], [!Border.BorderBrushProperty] = b[!BorderBrushProperty],
                    [!Border.BorderThicknessProperty] = b[!BorderThicknessProperty], [!Border.CornerRadiusProperty] = b[!CornerRadiusProperty],
                    Child = new ContentPresenter
                    {
                        [!ContentPresenter.ContentProperty] = b[!ContentProperty], [!Layoutable.MarginProperty] = b[!PaddingProperty],
                        [!ContentPresenter.HorizontalContentAlignmentProperty] = b[!HorizontalContentAlignmentProperty],
                        [!ContentPresenter.VerticalContentAlignmentProperty] = b[!VerticalContentAlignmentProperty],
                    },
                },
                new Border { BorderThickness = new Thickness(2), [!Border.BorderBrushProperty] = b[!RingProperty], [!Border.CornerRadiusProperty] = b[!CornerRadiusProperty], IsHitTestVisible = false },
            },
        });
        RenderTransform = TransformOperations.Parse("scale(1)");
        Transitions = [new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new CubicEaseOut() }];
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property != IsPointerOverProperty && e.Property != IsPressedProperty || _rest is null) return;
        Background = IsPointerOver ? _hover : _rest;
        double size = IsPressed ? 0.96 : IsPointerOver ? _grow : 1;
        RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"scale({size})"));
    }
}

/// <summary>Small builders used everywhere. Colors come from the active theme; switching theme builds the window again.</summary>
static class Ui
{
    public static IBrush Color(Level l) => l switch { Level.Ok => Look.P.Ok, Level.Warn => Look.P.Warn, Level.Bad => Look.P.Bad, _ => Look.P.Unknown };
    public static IBrush Soft(Level l) => l switch { Level.Ok => Look.P.OkSoft, Level.Warn => Look.P.WarnSoft, Level.Bad => Look.P.BadSoft, _ => Look.P.UnknownSoft };

    public static TextBlock T(string text, double size = 13.5, IBrush? fg = null, bool bold = false, Thickness margin = default, bool wrap = true) => new()
    {
        Text = text, FontSize = size, Foreground = fg ?? Look.P.Text, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, Margin = margin,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static Border Card(Control child, IBrush? background = null, Thickness? padding = null) => new()
    {
        Background = background ?? Look.P.Card, BorderBrush = Look.P.CardBorder, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(22),
        Padding = padding ?? new Thickness(20, 16), Child = child,
    };

    public static StackPanel Stack(double gap, params Control[] children) => Fill(new StackPanel { Spacing = gap }, children);
    public static StackPanel Across(double gap, params Control[] children) => Fill(new StackPanel { Spacing = gap, Orientation = Orientation.Horizontal }, children);

    public static P Fill<P>(P panel, IEnumerable<Control> children) where P : Panel
    {
        panel.Children.AddRange(children);
        return panel;
    }

    public static TextBlock Label(string text) => T(text, 13, Look.P.Accent2, true, new Thickness(4, 8, 0, 0));

    /// <summary>Status sign with a shape as well as a color. Drawn, because not every distro has a font with ✓.</summary>
    public static Control Icon(Level l, double size = 20)
    {
        var mark = new Path
        {
            Data = Geometry.Parse(l switch
            {
                Level.Ok => "M5.6,10.4 L8.7,13.4 L14.4,7",
                Level.Warn => "M10,5.2 L10,11.2 M10,14.3 L10,14.4",
                Level.Bad => "M6.6,6.6 L13.4,13.4 M13.4,6.6 L6.6,13.4",
                _ => "M7.4,7.9 C7.4,4.3 12.8,4.4 12.7,7.8 C12.6,9.8 10,9.7 10,12 M10,14.7 L10,14.8",
            }),
            Stroke = Look.P.OnStatus, StrokeThickness = 2.2, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
        };
        var box = new Viewbox { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Child = new Canvas { Width = 20, Height = 20, Children = { new Ellipse { Width = 20, Height = 20, Fill = Color(l) }, mark } } };
        AutomationProperties.SetName(box, LevelText.Label(l));
        return box;
    }

    public static Border Pill(Level l, string? text = null) => new()
    {
        Background = Soft(l), CornerRadius = new CornerRadius(20), Padding = new Thickness(9, 3, 11, 3), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
        Child = Across(6, new Ellipse { Width = 7, Height = 7, Fill = Color(l), VerticalAlignment = VerticalAlignment.Center }, T(text ?? LevelText.Label(l), 12, Color(l), true, wrap: false)),
    };

    /// <summary>left | middle (takes the room) | right</summary>
    public static Grid Line(Control? left, Control middle, Control? right, double gap = 12)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        if (left is not null) { left.Margin = new Thickness(0, 0, gap, 0); g.Children.Add(left); }
        Grid.SetColumn(middle, 1);
        g.Children.Add(middle);
        if (right is not null) { right.Margin = new Thickness(gap, 0, 0, 0); Grid.SetColumn(right, 2); g.Children.Add(right); }
        return g;
    }

    public static Tap Primary(string text, Action click) => new(T(text, 13.5, Look.P.OnAccent, true, wrap: false), text, click, Look.P.Accent, Look.P.AccentHover, 20, new Thickness(18, 10)) { VerticalAlignment = VerticalAlignment.Center };
    public static Tap Ghost(string text, Action click) => new(T(text, 13.5, bold: true, wrap: false), text, click, Look.P.BarBg, Look.P.GhostHover, 20, new Thickness(16, 9)) { BorderBrush = Look.P.CardBorder, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };

    /// <summary>A table of specs or readings: name on the left, value on the right.</summary>
    public static StackPanel Rows(IEnumerable<Row> rows)
    {
        var all = new StackPanel { Spacing = 1 };
        foreach (var r in rows)
        {
            if (r.Sub) { all.Children.Add(T(r.Value, 12.5, r.Level is { } sl && sl != Level.Ok ? Color(sl) : Look.P.Muted, margin: new Thickness(0, 0, 0, 5))); continue; }
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,3*"), Margin = new Thickness(0, 5) };
            var name = T(r.Label, 13, Look.P.Muted, margin: new Thickness(0, 0, 12, 0));
            name.VerticalAlignment = VerticalAlignment.Top;
            Control value = r.Level is { } l && l != Level.Ok ? Line(Icon(l, 15), T(r.Value, 13.5, Color(l)), null, 7) : T(r.Value);
            Grid.SetColumn(value, 1);
            g.Children.AddRange([name, value]);
            all.Children.Add(g);
        }
        return all;
    }

    public static Control Nya(Mood mood, double size) => new NyaView(mood) { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
}

/// <summary>Janitor Nya from assets/nya.txt in the theme's colors.</summary>
sealed class NyaView : Control
{
    static readonly Lazy<string> Source = new(() =>
    {
        using var s = typeof(NyaView).Assembly.GetManifestResourceStream("nya.txt")!;
        return new StreamReader(s).ReadToEnd();
    });
    readonly string[] _rows;

    public NyaView(Mood mood)
    {
        _rows = NyaArt.Face(mood, Source.Value);
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); // no thin lines between the pixels
        AutomationProperties.SetName(this, "Nya");
    }

    public override void Render(DrawingContext dc)
    {
        double unit = Math.Min(Bounds.Width, Bounds.Height) / NyaArt.Size;
        for (int y = 0; y < NyaArt.Size; y++)
            for (int x = 0; x < NyaArt.Size; x++)
                if (_rows[y][x] switch { 'o' => Look.P.NyaLine, 'w' => Look.P.NyaFur, 'g' => Look.P.NyaGlass, 'p' => Look.P.NyaCheek, _ => null } is { } b)
                    dc.FillRectangle(b, new Rect(x * unit, y * unit, unit, unit));
    }
}

/// <summary>Movement that goes on slowly: 12 times a second (enough for this, and easy on PCs that draw without a GPU), and only while the window is in use.</summary>
static class Motion
{
    static readonly Dictionary<Control, Action<double>> Living = [];
    static readonly DispatcherTimer Timer = new(TimeSpan.FromMilliseconds(80), DispatcherPriority.Background, Tick);
    static double _time;

    public static bool Allowed { get; set; } = true;
    /// <summary>Turned off when it costs too much: without a working graphics card the CPU draws every frame.</summary>
    static bool Ambient = true;
    static TimeSpan _cpu;
    static long _since;
    static int _ticks;

    public static bool TooMuch(double cpuSeconds, double seconds) => seconds > 0 && cpuSeconds / seconds > 0.12;

    static void Watch()
    {
        if (++_ticks % 50 != 0) return; // every 4 seconds
        var cpu = Environment.CpuUsage.TotalTime;
        double seconds = _since == 0 ? 0 : System.Diagnostics.Stopwatch.GetElapsedTime(_since).TotalSeconds;
        // The first 4 seconds are the start and the scan, and after a pause the time doesn't count
        if (_ticks > 50 && seconds < 8 && TooMuch((cpu - _cpu).TotalSeconds, seconds))
        {
            Ambient = false;
            Timer.Stop();
            Log.Info("Slow movement turned off: this PC draws without its graphics card");
        }
        (_cpu, _since) = (cpu, System.Diagnostics.Stopwatch.GetTimestamp());
    }
    public static bool Awake { set { if (value && Allowed && Ambient && Living.Count > 0) Timer.Start(); else Timer.Stop(); } }

    public static void Alive(Control c, Action<double> tick)
    {
        c.AttachedToVisualTree += (_, _) => { Living[c] = tick; if (Allowed && Ambient) Timer.Start(); };
        c.DetachedFromVisualTree += (_, _) => { Living.Remove(c); if (Living.Count == 0) Timer.Stop(); };
    }

    static void Tick(object? s, EventArgs e)
    {
        Watch();
        _time += 0.08;
        foreach (var tick in Living.Values.ToArray()) tick(_time);
    }

    /// <summary>The parts of a new page rise in one after another.</summary>
    public static void Enter(IEnumerable<Control> parts)
    {
        if (!Allowed) return;
        int i = 0;
        foreach (var p in parts)
        {
            var wait = TimeSpan.FromMilliseconds(Math.Min(i++, 10) * 35);
            p.Opacity = 0;
            if (p is not Tap) p.RenderTransform = TransformOperations.Parse("translateY(16px)");
            Dispatcher.UIThread.Post(() =>
            {
                p.Transitions = [.. p.Transitions ?? [], new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(240), Delay = wait }];
                if (p is not Tap) p.Transitions.Add(new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(380), Delay = wait, Easing = new BackEaseOut() });
                p.Opacity = 1;
                if (p is not Tap) p.RenderTransform = TransformOperations.Parse("translateY(0px)");
            }, DispatcherPriority.Loaded);
        }
    }
}
