using System.Globalization;
using System.Text.Json;

namespace PCHealth.Core;

/// <summary>Display language. English by default, Indonesian through Settings.</summary>
public static class L
{
    public static readonly (string Code, string Name)[] Languages = [("en", "English"), ("id", "Bahasa Indonesia")];

    static CultureInfo _culture = new("en-US");

    public static string Code { get; private set; } = "en";

    /// <summary>Pick the text for the active language.</summary>
    public static string T(string en, string id) => Code == "id" ? id : en;

    /// <summary>Count + English noun: "1 driver", "3 drivers".</summary>
    public static string Count(int n, string noun) => $"{n:N0} {noun}{(n == 1 ? "" : "s")}";

    /// <summary>Use the saved language, or <paramref name="overrideCode"/> if given.</summary>
    public static void Load(string? overrideCode = null) => Use(overrideCode ?? Prefs.Current.Language);

    /// <summary>Switch language along with its date and number format.</summary>
    public static void Use(string code)
    {
        Code = Languages.Any(l => l.Code == code) ? code : "en";
        var ci = new CultureInfo(Code == "id" ? "id-ID" : "en-US");
        // The Linux version runs without the system's language data (ICU), which many distros leave out
        if (Code == "id" && ci.NumberFormat.NumberDecimalSeparator != ",") Indonesian(ci);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = _culture = ci;
        Apply();
    }

    /// <summary>Write the Indonesian number and date format into a culture that lacks it.</summary>
    public static void Indonesian(CultureInfo c)
    {
        (c.NumberFormat.NumberDecimalSeparator, c.NumberFormat.NumberGroupSeparator) = (",", ".");
        string[] months = ["Jan", "Feb", "Mar", "Apr", "Mei", "Jun", "Jul", "Agu", "Sep", "Okt", "Nov", "Des", ""];
        (c.DateTimeFormat.AbbreviatedMonthNames, c.DateTimeFormat.AbbreviatedMonthGenitiveNames) = (months, months);
    }

    /// <summary>
    /// Apply the active language's format to the running context. WPF calls events and OnRender with
    /// the Windows default format, so call this at the start of code that formats numbers or dates.
    /// </summary>
    public static void Apply() => CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = _culture;

    /// <summary>Save the active language (the saved theme doesn't change).</summary>
    public static void Save() => Prefs.Update(p => p with { Language = Code });
}
