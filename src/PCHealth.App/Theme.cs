using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>
/// The only place with color codes (see docs/UI.md). Themes: Midnight (default, dark purple-pink like NyaLauncy)
/// and Classic (light). Code uses Ui.* / Theme.P; XAML uses DynamicResource with the same keys.
/// </summary>
static class Theme
{
    public sealed record Palette(
        bool Dark,
        Brush Bg, Brush SideBg, Brush Card, Brush CardBorder, Brush Divider,
        Brush Text, Brush Muted, Brush Faint,
        Brush Accent, Brush AccentHover, Brush OnAccent, Brush Accent2,
        Brush NavSelected, Brush RowHover, Brush GhostHover, Brush CodeBg,
        Brush Ok, Brush Warn, Brush Bad, Brush Unknown,
        Brush OkSoft, Brush WarnSoft, Brush BadSoft, Brush UnknownSoft,
        Brush OnStatus,
        // Janitor Nya colors: fur, outline, glasses, cheeks
        Brush NyaFur, Brush NyaLine, Brush NyaGlass, Brush NyaCheek);

    static SolidColorBrush B(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();
        return b;
    }

    static readonly Palette Midnight = new(
        Dark: true,
        Bg: B("#17121F"), SideBg: B("#1C1626"), Card: B("#221A2E"), CardBorder: B("#3A2D4C"), Divider: B("#2E2440"),
        Text: B("#F3ECF8"), Muted: B("#B6A8C8"), Faint: B("#9184A6"),
        Accent: B("#FF5FA2"), AccentHover: B("#FF7FB6"), OnAccent: B("#2A0D1C"), Accent2: B("#7CC8FF"),
        NavSelected: B("#3B2341"), RowHover: B("#2B2138"), GhostHover: B("#30253F"), CodeBg: B("#1A1424"),
        Ok: B("#4ADE80"), Warn: B("#FFC44D"), Bad: B("#FF6B6B"), Unknown: B("#8C7FA0"),
        OkSoft: B("#173626"), WarnSoft: B("#3A2E12"), BadSoft: B("#3F1A22"), UnknownSoft: B("#2E2440"),
        OnStatus: B("#17121F"),
        NyaFur: B("#F3ECF8"), NyaLine: B("#2A1E38"), NyaGlass: B("#7CC8FF"), NyaCheek: B("#FF5FA2"));

    static readonly Palette Classic = new(
        Dark: false,
        Bg: B("#F3F4F6"), SideBg: B("#FFFFFF"), Card: B("#FFFFFF"), CardBorder: B("#E3E6EA"), Divider: B("#EEF0F2"),
        Text: B("#1B1F24"), Muted: B("#5F6670"), Faint: B("#8A919B"),
        Accent: B("#1D5BD6"), AccentHover: B("#1849B0"), OnAccent: B("#FFFFFF"), Accent2: B("#1D5BD6"),
        NavSelected: B("#E8EEFC"), RowHover: B("#F4F6F8"), GhostHover: B("#F1F3F5"), CodeBg: B("#F6F7F9"),
        Ok: B("#1E9A57"), Warn: B("#946200"), Bad: B("#D13A3A"), Unknown: B("#656C76"),
        OkSoft: B("#E7F5EC"), WarnSoft: B("#FCF3DC"), BadSoft: B("#FBE8E8"), UnknownSoft: B("#EEF0F2"),
        OnStatus: B("#FFFFFF"),
        NyaFur: B("#FFFFFF"), NyaLine: B("#2A1E38"), NyaGlass: B("#2F6FEB"), NyaCheek: B("#FF8FB8"));

    public static Palette P { get; private set; } = Midnight;
    public static string Name { get; private set; } = "Midnight";

    /// <summary>Apply a theme to the app. Unknown name → Midnight.</summary>
    public static void Apply(string name)
    {
        Name = name == "Classic" ? "Classic" : "Midnight";
        P = Name == "Classic" ? Classic : Midnight;

        var r = Application.Current.Resources;
        r["ContentBg"] = P.Bg;
        r["SideBg"] = P.SideBg;
        r["CardBg"] = P.Card;
        r["CardBorder"] = P.CardBorder;
        r["Text"] = P.Text;
        r["Muted"] = P.Muted;
        r["Accent"] = P.Accent;
        r["AccentHover"] = P.AccentHover;
        r["OnAccent"] = P.OnAccent;
        r["NavSelected"] = P.NavSelected;
        r["RowHover"] = P.RowHover;
        r["GhostHover"] = P.GhostHover;

        foreach (Window w in Application.Current.Windows) DarkTitleBar(w);
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Dark Windows title bar in the dark theme (Windows 10 20H1+ / 11; silently ignored on older versions).</summary>
    public static void DarkTitleBar(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        int on = P.Dark ? 1 : 0;
        try { DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)); } catch { }
    }
}
