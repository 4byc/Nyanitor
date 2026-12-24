using System.Windows;
using System.Windows.Controls;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>
/// Overview page, status first: (1) the big verdict, (2) what to do, (3) the list of categories.
/// Every row can be clicked to open its details.
/// </summary>
static class OverviewPage
{
    const int MaxUrgent = 3;

    public static UIElement Build(Summary? s, IReadOnlyDictionary<string, CheckResult> results,
                                  bool scanning, string? scanningCheck, string? scanTime, Action<string> open)
    {
        var page = new StackPanel();
        page.Children.Add(Hero(s, scanning, scanningCheck, scanTime));

        if (s is not null)
        {
            page.Children.Add(Label(L.T("What to do", "Yang perlu kamu lakukan")));
            var (top, more) = s.Urgent(MaxUrgent);
            var list = new StackPanel();
            foreach (var a in top)
                list.Children.Add(Row(Ui.Icon(a.Level, 20), a.Category, Ui.T(a.Text, 13.5), null, () => open(CheckName(a.Category) ?? "Advice")));
            if (top.Count == 0)
                list.Children.Add(Ui.T(L.T("Nothing urgent. Your PC doesn't need anything right now.", "Tidak ada yang mendesak — PC kamu tidak butuh apa-apa sekarang."),
                                       13.5, Ui.Muted, margin: new Thickness(12, 10, 12, 10)));
            if (more > 0)
            {
                var link = new Button { Style = (Style)Application.Current.FindResource("ListRow"), Padding = new Thickness(12, 8, 12, 8) };
                link.Content = Ui.T(L.T(more == 1 ? "+1 more suggestion" : $"+{more} more suggestions", $"+{more} saran lain"), 13, Ui.Accent, FontWeights.SemiBold);
                link.Click += (_, _) => open("Advice");
                list.Children.Add(link);
            }
            page.Children.Add(Panel(list));
        }

        page.Children.Add(Label(L.T("Checks", "Kategori")));
        var cats = new StackPanel();
        foreach (var (name, _) in Scanner.Checks)
        {
            results.TryGetValue(name, out var r);
            UIElement icon = r is null ? Waiting() : Ui.Icon(r.Level, 20);
            var body = new StackPanel();
            if (r is null)
                body.Children.Add(Ui.T(name == scanningCheck ? L.T("Scanning…", "Memindai…") : L.T("Waiting", "Menunggu"), 13.5, Ui.Muted));
            else
            {
                body.Children.Add(Ui.T(r.Verdict, 13.5));
                if (r.Highlights.FirstOrDefault() is string h)
                    body.Children.Add(Ui.T(h, 12.5, Ui.Muted, margin: new Thickness(0, 2, 0, 0)));
            }
            cats.Children.Add(Row(icon, Scanner.Title(name), body, r is null ? null : Ui.Pill(r.Level), () => open(name)));
        }
        page.Children.Add(Panel(cats));
        return page;
    }

    static Border Hero(Summary? s, bool scanning, string? scanningCheck, string? scanTime)
    {
        var level = s?.Level ?? Level.Unknown;
        string title = s?.Title ?? (scanning ? L.T($"Scanning {Scanner.Title(scanningCheck)}…", $"Memindai {Scanner.Title(scanningCheck)}…") : L.T("Not scanned yet", "Belum dipindai"));
        string detail = s?.Detail ?? L.T("This takes about a minute. The live charts keep running under Hardware → Live.", "Butuh sekitar satu menit. Grafik live tetap berjalan di Hardware → Live.");

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        // Janitor Nya with a small status icon in the corner (the icon stays: readable without telling colors apart)
        var mood = Nya.MoodFor(s?.Level, scanning || s is null);
        var nya = new Grid { Width = 72, Height = 72, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 18, 0) };
        nya.Children.Add(NyaView.Face(mood, 64));
        var badge = Ui.Icon(level, 22);
        badge.HorizontalAlignment = HorizontalAlignment.Right;
        badge.VerticalAlignment = VerticalAlignment.Bottom;
        nya.Children.Add(badge);
        g.Children.Add(nya);

        var text = new StackPanel();
        text.Children.Add(Ui.T(title, 22, Ui.Color(level), FontWeights.SemiBold));
        text.Children.Add(Ui.T(detail, 13.5, margin: new Thickness(0, 4, 0, 0)));
        var says = Ui.T("“" + Nya.Say(mood, (scanTime ?? "").Sum(ch => ch)) + "”  — Nya", 13, Ui.Accent, margin: new Thickness(0, 8, 0, 0));
        says.FontStyle = FontStyles.Italic;
        text.Children.Add(says);
        if (s is not null && scanTime is not null)
            text.Children.Add(Ui.T(L.T($"Scanned at {scanTime}", $"Dipindai {scanTime}"), 12.5, Ui.Muted, margin: new Thickness(0, 6, 0, 0)));
        Grid.SetColumn(text, 1);
        g.Children.Add(text);

        return new Border
        {
            Background = Ui.Soft(level),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(22, 20, 22, 20),
            Child = g,
        };
    }

    /// <summary>Row: icon | name | content | (pill) | ›</summary>
    static Button Row(UIElement icon, string tag, UIElement body, UIElement? right, Action click)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });

        if (icon is FrameworkElement fi) fi.HorizontalAlignment = HorizontalAlignment.Left;
        g.Children.Add(icon);
        var name = Ui.T(tag, 13.5, weight: FontWeights.SemiBold, wrap: false);
        name.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(name, 1);
        g.Children.Add(name);
        if (body is FrameworkElement fb) fb.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(body, 2);
        g.Children.Add(body);
        if (right is FrameworkElement fr)
        {
            fr.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(fr, 3);
            g.Children.Add(fr);
        }
        var chevron = Ui.Glyph("\uE76C", 11, Ui.Faint);
        chevron.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(chevron, 4);
        g.Children.Add(chevron);

        var b = new Button { Style = (Style)Application.Current.FindResource("ListRow"), Content = g };
        System.Windows.Automation.AutomationProperties.SetName(b, tag);
        b.Click += (_, _) => click();
        return b;
    }

    static FrameworkElement Waiting() => new Border
    {
        Width = 20, Height = 20, CornerRadius = new CornerRadius(10),
        BorderBrush = Ui.CardBorder, BorderThickness = new Thickness(2),
        VerticalAlignment = VerticalAlignment.Center,
    };

    static TextBlock Label(string text) =>
        Ui.T(text, 13, Ui.Accent2, FontWeights.SemiBold, new Thickness(4, 22, 0, 8));

    static Border Panel(UIElement child)
    {
        var card = Ui.Card(child, new Thickness(0));
        card.Padding = new Thickness(6);
        return card;
    }

    static string? CheckName(string title) =>
        Scanner.Checks.Select(c => c.Name).FirstOrDefault(n => Scanner.Title(n) == title);
}
