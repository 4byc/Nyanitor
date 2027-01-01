using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using PCHealth.Core;

namespace PCHealth.App;

// Small UI element builders used everywhere. Pages are built in code so the
// CheckResult data maps straight onto the view without complicated bindings.
static class Ui
{
    public static SolidColorBrush B(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }

    // Colors come from the active theme (Theme.cs). Properties, not fields: switching theme → pages are rebuilt with the new colors.
    public static Brush Text => Theme.P.Text;
    public static Brush Muted => Theme.P.Muted;
    public static Brush Faint => Theme.P.Faint;
    public static Brush CardBorder => Theme.P.CardBorder;
    public static Brush Divider => Theme.P.Divider;
    public static Brush CodeBg => Theme.P.CodeBg;
    public static Brush Accent => Theme.P.Accent;
    /// <summary>Light blue for section titles (accent blue in Classic).</summary>
    public static Brush Accent2 => Theme.P.Accent2;

    public static Brush Color(Level l) => l switch
    {
        Level.Ok => Theme.P.Ok,
        Level.Warn => Theme.P.Warn,
        Level.Bad => Theme.P.Bad,
        _ => Theme.P.Unknown,
    };

    public static Brush Soft(Level l) => l switch
    {
        Level.Ok => Theme.P.OkSoft,
        Level.Warn => Theme.P.WarnSoft,
        Level.Bad => Theme.P.BadSoft,
        _ => Theme.P.UnknownSoft,
    };

    public static TextBlock T(string text, double size = 13.5, Brush? fg = null, FontWeight? weight = null,
                              Thickness? margin = null, bool wrap = true) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = fg ?? Text,
        FontWeight = weight ?? FontWeights.Normal,
        Margin = margin ?? new Thickness(0),
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
    };

    public static Border Card(UIElement child, Thickness? margin = null, Brush? background = null) => new()
    {
        Background = background ?? Theme.P.Card,
        BorderBrush = CardBorder,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(22),
        Padding = new Thickness(20, 16, 20, 16),
        Margin = margin ?? new Thickness(0, 0, 0, 14),
        Child = child,
    };

    public static Ellipse Dot(Level l, double size = 8) => new()
    {
        Width = size,
        Height = size,
        Fill = Color(l),
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static Brush NavSelected => Theme.P.NavSelected;

    /// <summary>Status icon with a shape (✓ ! ✕ ?) in a colored circle — readable without telling colors apart.</summary>
    public static Grid Icon(Level l, double size = 20)
    {
        var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        g.Children.Add(new Ellipse { Fill = Color(l) });
        g.Children.Add(new TextBlock
        {
            Text = l switch { Level.Ok => "✓", Level.Warn => "!", Level.Bad => "✕", _ => "?" },
            Foreground = Theme.P.OnStatus,
            FontWeight = FontWeights.Bold,
            FontSize = size * 0.58,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, size * 0.04),
        });
        System.Windows.Automation.AutomationProperties.SetName(g, LevelText.Label(l));
        return g;
    }

    /// <summary>Glyph from the Windows icon font (Fluent on Win11, MDL2 as fallback).</summary>
    public static TextBlock Glyph(string code, double size = 16, Brush? fg = null) => new()
    {
        Text = code,
        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontSize = size,
        Foreground = fg ?? Text,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A round button with only a symbol.</summary>
    public static Button IconButton(string code, string name, Action click)
    {
        var b = new Button { Content = Glyph(code, 14), Style = (Style)Application.Current.FindResource("IconButton"), ToolTip = name, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return Motion.Press(b);
    }

    /// <summary>Colored status label, e.g. [● Watch].</summary>
    public static Border Pill(Level l, string? text = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Dot(l, 7));
        sp.Children.Add(T(text ?? LevelText.Label(l), 12, Color(l), FontWeights.SemiBold, new Thickness(6, 0, 0, 0), wrap: false));
        return new Border
        {
            Background = Soft(l),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(9, 3, 11, 3),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = sp,
        };
    }

    /// <summary>Bulleted line with a colored dot on the left.</summary>
    public static UIElement Bullet(Level l, string text, double size = 13.5, string? tag = null)
    {
        var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var dot = Dot(l, 7);
        dot.VerticalAlignment = VerticalAlignment.Top;
        dot.Margin = new Thickness(0, size * 0.55, 0, 0);
        g.Children.Add(dot);

        var tb = T("", size);
        if (tag is not null)
            tb.Inlines.Add(new System.Windows.Documents.Run(tag + "  ") { Foreground = Muted, FontWeight = FontWeights.SemiBold });
        tb.Inlines.Add(new System.Windows.Documents.Run(text));
        Grid.SetColumn(tb, 1);
        g.Children.Add(tb);
        return g;
    }
}
