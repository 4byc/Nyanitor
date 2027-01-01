using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>
/// The only place with color codes (see docs/UI.md). Midnight (default, dark purple-pink like NyaLauncy) and
/// Classic (light) are written out; the other dark themes follow from their background and accent.
/// Code uses Ui.* / Theme.P; XAML uses DynamicResource with the same keys. The names are in Prefs.Themes.
/// </summary>
static class Theme
{
    public sealed record Palette
    {
        public bool Dark { get; init; } = true;
        public required Brush Bg, SideBg, Card, BarBg, CardBorder, Divider, Text, Muted, Faint,
            Accent, AccentHover, OnAccent, Accent2, NavSelected, RowHover, GhostHover, CodeBg,
            AccentSoft, Unknown, OkSoft, WarnSoft, BadSoft, UnknownSoft, OnStatus;
        public Brush Ok = B(OkColor), Warn = B(WarnColor), Bad = B(BadColor);
        // Janitor Nya: fur and outline. Her glasses and cheeks use the accents.
        public Brush NyaFur = B("#F3ECF8"), NyaLine = B("#2A1E38");
        public Brush NyaGlass => Accent2;
        public Brush NyaCheek => Accent;
    }

    const string OkColor = "#4ADE80", WarnColor = "#FFC44D", BadColor = "#FF6B6B";

    static readonly Dictionary<string, Palette> All = new()
    {
        ["Midnight"] = new()
        {
            Bg = B("#17121F"), SideBg = B("#1C1626"), Card = B("#221A2E"), BarBg = B("#2B2138"), CardBorder = B("#3A2D4C"), Divider = B("#2E2440"),
            Text = B("#F3ECF8"), Muted = B("#B6A8C8"), Faint = B("#9184A6"),
            Accent = B("#FF5FA2"), AccentHover = B("#FF7FB6"), OnAccent = B("#2A0D1C"), Accent2 = B("#7CC8FF"),
            NavSelected = B("#3B2341"), RowHover = B("#2B2138"), GhostHover = B("#30253F"), CodeBg = B("#1A1424"),
            AccentSoft = B("#5A2247"), Unknown = B("#8C7FA0"),
            OkSoft = B("#173626"), WarnSoft = B("#3A2E12"), BadSoft = B("#3F1A22"), UnknownSoft = B("#2E2440"),
            OnStatus = B("#17121F"),
        },
        ["Black"] = MakeDark("#000000", "#FF5FA2", "#7CC8FF", "#2A0D1C"),
        ["Ember"] = MakeDark("#120B09", "#FFB4A2", "#F2C879", "#3A120A"),
        ["Ocean"] = MakeDark("#0B141B", "#4FD1E0", "#9DB8FF", "#04272C"),
        ["Matcha"] = MakeDark("#0F150F", "#A6D977", "#F0D078", "#16290A"),
        ["Classic"] = new()
        {
            Dark = false,
            Bg = B("#F3F4F6"), SideBg = B("#FFFFFF"), Card = B("#FFFFFF"), BarBg = B("#FFFFFF"), CardBorder = B("#DDE1E7"), Divider = B("#EEF0F2"),
            Text = B("#1B1F24"), Muted = B("#5F6670"), Faint = B("#8A919B"),
            Accent = B("#1D5BD6"), AccentHover = B("#1849B0"), OnAccent = B("#FFFFFF"), Accent2 = B("#1D5BD6"),
            NavSelected = B("#DFE8FC"), RowHover = B("#E9EDF3"), GhostHover = B("#EDF0F4"), CodeBg = B("#F6F7F9"),
            AccentSoft = B("#D3E0FB"), Unknown = B("#656C76"),
            OkSoft = B("#E7F5EC"), WarnSoft = B("#FCF3DC"), BadSoft = B("#FBE8E8"), UnknownSoft = B("#EEF0F2"),
            OnStatus = B("#FFFFFF"),
            Ok = B("#1E9A57"), Warn = B("#946200"), Bad = B("#D13A3A"), NyaFur = B("#FFFFFF"),
        },
    };

    public static Palette P { get; private set; } = All["Midnight"];
    public static string Name { get; private set; } = "Midnight";

    /// <summary>The colors of a theme. Unknown name → Midnight.</summary>
    public static Palette Get(string name) => All.GetValueOrDefault(name) ?? All["Midnight"];

    /// <summary>Apply a theme to the app. Whatever is already drawn keeps its colors until it is made again.</summary>
    public static void Apply(string name)
    {
        P = Get(name);
        Name = All.ContainsKey(name) ? name : "Midnight";

        var r = Application.Current.Resources;
        r["ContentBg"] = P.Bg;
        r["SideBg"] = P.SideBg;
        r["CardBg"] = P.Card;
        r["BarBg"] = P.BarBg;
        r["CardBorder"] = P.CardBorder;
        r["Text"] = P.Text;
        r["Muted"] = P.Muted;
        r["Accent"] = P.Accent;
        r["AccentHover"] = P.AccentHover;
        r["OnAccent"] = P.OnAccent;
        r["NavSelected"] = P.NavSelected;
        r["RowHover"] = P.RowHover;
        r["GhostHover"] = P.GhostHover;
        r["FocusRing"] = P.Accent2;

        foreach (Window w in Application.Current.Windows) Frame(w);
    }

    /// <summary>The theme after this one, for the button at the top of the window.</summary>
    public static string Next => Prefs.Themes[(Array.IndexOf(Prefs.Themes, Name) + 1) % Prefs.Themes.Length];

    static Palette MakeDark(string background, string accent, string accent2, string onAccent)
    {
        var (bg, strong) = (C(background), C(accent));
        var tint = Mix(strong, Colors.White, 0.5);
        var text = Mix(Colors.White, strong, 0.07);
        Brush Lift(double by) => F(Mix(bg, tint, by));
        Brush Soft(string status) => F(Mix(bg, C(status), 0.17));
        return new Palette
        {
            Bg = F(bg), SideBg = Lift(0.06), Card = Lift(0.09), BarBg = Lift(0.14), CardBorder = Lift(0.2), Divider = Lift(0.15),
            Text = F(text), Muted = F(Mix(bg, text, 0.68)), Faint = F(Mix(bg, text, 0.55)),
            Accent = F(strong), AccentHover = F(Mix(strong, Colors.White, 0.2)), OnAccent = B(onAccent), Accent2 = B(accent2),
            NavSelected = F(Mix(bg, strong, 0.26)), RowHover = Lift(0.13), GhostHover = Lift(0.16), CodeBg = Lift(0.03),
            AccentSoft = F(Mix(bg, strong, 0.34)), Unknown = F(Mix(bg, text, 0.55)),
            OkSoft = Soft(OkColor), WarnSoft = Soft(WarnColor), BadSoft = Soft(BadColor), UnknownSoft = Lift(0.15),
            OnStatus = F(bg),
        };
    }

    static Color Mix(Color a, Color b, double part) => Color.FromRgb((byte)(a.R + (b.R - a.R) * part), (byte)(a.G + (b.G - a.G) * part), (byte)(a.B + (b.B - a.B) * part));
    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static SolidColorBrush B(string hex) => F(C(hex));

    static SolidColorBrush F(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Window frame in the theme's brightness, with round corners (Windows 10 20H1+ / 11; silently ignored on older versions).</summary>
    public static void Frame(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        int dark = P.Dark ? 1 : 0, round = 2;
        try
        {
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
        }
        catch { }
    }
}
