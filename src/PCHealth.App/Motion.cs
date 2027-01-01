using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PCHealth.App;

/// <summary>All movement in the window. Everything is off when animations are off in Windows.</summary>
static class Motion
{
    static readonly IEasingFunction Ease = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    static readonly IEasingFunction Spring = Frozen(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.55 });

    static readonly Dictionary<FrameworkElement, Action<double>> living = [];
    static readonly Stopwatch life = new();
    // Slow movement needs no more than this, and a timer lets the window rest in between
    static readonly System.Windows.Threading.DispatcherTimer frames = new(TimeSpan.FromMilliseconds(40), System.Windows.Threading.DispatcherPriority.Render, Frame, System.Windows.Threading.Dispatcher.CurrentDispatcher) { IsEnabled = false };
    static bool awake;

    /// <summary>Off for the pictures.</summary>
    public static bool Allowed { get; set; } = true;
    public static bool On => Allowed && SystemParameters.ClientAreaAnimation;

    /// <summary>Comes in from a little to the side or below, and settles like a spring.</summary>
    public static void Enter(UIElement e, double fromX, double fromY = 0, int delayMs = 0, double fromScale = 1)
    {
        if (!On) return;
        var (scale, move) = Transforms(e);
        Play(move, TranslateTransform.XProperty, fromX, 0, 420, delayMs, Spring);
        Play(move, TranslateTransform.YProperty, fromY, 0, 420, delayMs, Spring);
        if (fromScale != 1)
        {
            Play(scale, ScaleTransform.ScaleXProperty, fromScale, 1, 420, delayMs, Spring);
            Play(scale, ScaleTransform.ScaleYProperty, fromScale, 1, 420, delayMs, Spring);
        }
        Fade(e, delayMs);
    }

    /// <summary>The parts of a page come in one after another.</summary>
    public static void EnterParts(UIElement page, double fromX, double fromY, int delayMs = 0)
    {
        if (!On) return;
        foreach (var part in Parts(page))
        {
            Enter(part, fromX, fromY, delayMs, 0.94);
            delayMs += 60;
        }
    }

    static IEnumerable<UIElement> Parts(UIElement e) => e switch
    {
        { Visibility: not Visibility.Visible } => [],
        StackPanel { Orientation: Orientation.Vertical } or TileGrid or System.Windows.Controls.Primitives.UniformGrid => ((Panel)e).Children.Cast<UIElement>().SelectMany(Parts),
        ContentControl { Content: Panel inside } and not Button => Parts(inside),
        _ => [e],
    };

    /// <summary>Fades in to the opacity the element already has.</summary>
    public static void Fade(UIElement e, int delayMs = 0)
    {
        if (On) Play(e, UIElement.OpacityProperty, 0, (double)e.GetAnimationBaseValue(UIElement.OpacityProperty), 220, delayMs, Ease);
    }

    /// <summary>A small jump, for Nya.</summary>
    public static void Hop(UIElement e)
    {
        if (!On) return;
        Transforms(e).Move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -12, TimeSpan.FromMilliseconds(150)) { AutoReverse = true, EasingFunction = Ease, FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Jumps out for a moment.</summary>
    public static void Bump(UIElement e) => Size(e, 1.1, 90, then: 1);

    /// <summary>Gives way while it is pressed and springs back. May also grow under the mouse.</summary>
    public static T Press<T>(T e, double hover = 1) where T : FrameworkElement
    {
        double Rest() => e.IsMouseOver ? hover : 1;
        e.PreviewMouseLeftButtonDown += (_, _) => Size(e, 0.94, 90);
        e.PreviewMouseLeftButtonUp += (_, _) => Size(e, Rest(), 320);
        if (hover != 1) e.MouseEnter += (_, _) => Size(e, hover, 260);
        e.MouseLeave += (_, a) =>
        {
            if (hover != 1 || a.LeftButton == MouseButtonState.Pressed) Size(e, 1, 260);
        };
        return e;
    }

    /// <summary>Grows or shrinks to a size and stays there, or goes on to <paramref name="then"/>.</summary>
    public static void Size(UIElement e, double size, int ms, double? then = null)
    {
        if (!On) return;
        var scale = Transforms(e).Scale;
        var change = new DoubleAnimationUsingKeyFrames { KeyFrames = { new EasingDoubleKeyFrame(size, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), size < 1 ? Ease : Spring) } };
        if (then is { } last) change.KeyFrames.Add(new EasingDoubleKeyFrame(last, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms + 320)), Spring));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, change);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, change);
    }

    /// <summary>Slides to a height and stays there. It stretches a little on the way.</summary>
    public static void SlideTo(UIElement e, double y, bool animate)
    {
        var (scale, move) = Transforms(e);
        if (!On || !animate)
        {
            move.BeginAnimation(TranslateTransform.YProperty, null);
            move.Y = y;
            return;
        }
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, TimeSpan.FromMilliseconds(380)) { EasingFunction = Spring });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 1.3, TimeSpan.FromMilliseconds(120)) { AutoReverse = true, EasingFunction = Ease, FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Calls <paramref name="tick"/> with the time in seconds 25 times a second, while the element is on screen and the window is in use.</summary>
    public static T Alive<T>(T e, Action<double> tick) where T : FrameworkElement
    {
        e.Loaded += (_, _) => { living[e] = tick; Run(); };
        e.Unloaded += (_, _) => { living.Remove(e); Run(); };
        return e;
    }

    /// <summary>Whether the window is in use. Behind another window nothing moves by itself, so Nyanitor does not add to the load it measures.</summary>
    public static void Awake(bool on)
    {
        on &= On;
        if (on == awake) return;
        awake = on;
        Run();
    }

    static void Run()
    {
        bool run = awake && living.Count > 0;
        if (run == frames.IsEnabled) return;
        frames.IsEnabled = run;
        if (run) life.Start();
        else life.Stop();
    }

    static void Frame(object? sender, EventArgs e)
    {
        foreach (var (element, tick) in living.ToArray())
            if (element.IsVisible) tick(life.Elapsed.TotalSeconds);
    }

    // One pair per element, so that two movements never replace each other
    static (ScaleTransform Scale, TranslateTransform Move) Transforms(UIElement e)
    {
        if (e.RenderTransform is TransformGroup { Children: [ScaleTransform s, TranslateTransform m] }) return (s, m);
        var (scale, move) = (new ScaleTransform(1, 1), new TranslateTransform());
        e.RenderTransformOrigin = new Point(0.5, 0.5);
        e.RenderTransform = new TransformGroup { Children = { scale, move } };
        return (scale, move);
    }

    // Stays at the first value during the delay; without that the element would show up and vanish again
    static void Play(IAnimatable target, DependencyProperty property, double from, double to, int ms, int delayMs, IEasingFunction ease) =>
        target.BeginAnimation(property, new DoubleAnimationUsingKeyFrames
        {
            KeyFrames =
            {
                new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)),
                new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delayMs))),
                new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delayMs + ms)), ease),
            },
            FillBehavior = FillBehavior.Stop,
        });

    static IEasingFunction Frozen(EasingFunctionBase ease)
    {
        ease.Freeze();
        return ease;
    }
}
