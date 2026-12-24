using System.Windows;
using System.Windows.Controls;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>
/// Overview = the dashboard: (1) the big verdict, (2) live tiles (CPU, GPU, RAM, Storage, Logs) that open their page,
/// (3) the few things worth doing. The details live in Hardware and Logs, not here.
/// </summary>
static class OverviewPage
{
    const int MaxUrgent = 3;

    public static UIElement Build(Summary? s, IReadOnlyDictionary<string, CheckResult> results,
                                  bool scanning, string? scanningCheck, string? scanTime, Action<string> open,
                                  IReadOnlyList<HwComponent>? hw, IReadOnlyList<LiveSample> samples, int columns, out Action refresh)
    {
        var page = new StackPanel();
        page.Children.Add(Hero(s, scanning, scanningCheck, scanTime));
        page.Children.Add(Tiles(results, scanning, hw, samples, columns, open, out refresh));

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

        return page;
    }

    /// <summary>The dashboard tiles: one big live number or status each, updated every second.</summary>
    static UIElement Tiles(IReadOnlyDictionary<string, CheckResult> results, bool scanning, IReadOnlyList<HwComponent>? hw,
                           IReadOnlyList<LiveSample> samples, int columns, Action<string> open, out Action refresh)
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = columns, Margin = new Thickness(-5, 12, -5, 0) };
        var updates = new List<Action<LiveSample>>();
        static string N(float? v, string fmt, string unit) => v is float f ? f.ToString(fmt) + unit : "–";
        Level? Check(string name) => !scanning && results.TryGetValue(name, out var r) ? r.Level : null;

        void Tile(string kind, string label, string page, Level? health, Func<LiveSample, (string Big, string Sub)>? live, (string Big, string Sub, Level? Color)? fixedValue)
        {
            var sp = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var icon = PartIcon.Create(kind, 15, Ui.Accent);
            icon.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(icon, Dock.Left);
            head.Children.Add(icon);
            if (health is Level h && h != Level.Ok)
            {
                var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Ui.Color(h), VerticalAlignment = VerticalAlignment.Center, ToolTip = LevelText.Label(h) };
                DockPanel.SetDock(dot, Dock.Right);
                head.Children.Add(dot);
            }
            head.Children.Add(Ui.T(label, 12.5, Ui.Muted, wrap: false));
            sp.Children.Add(head);
            var big = Ui.T("–", 24, Ui.Text, FontWeights.SemiBold, wrap: false);
            big.TextTrimming = TextTrimming.CharacterEllipsis;
            var sub = Ui.T("", 12, Ui.Muted, margin: new Thickness(0, 2, 0, 0), wrap: false);
            sub.TextTrimming = TextTrimming.CharacterEllipsis;
            sp.Children.Add(big);
            sp.Children.Add(sub);
            if (fixedValue is var (fb, fs, fc))
            {
                big.Text = fb;
                sub.Text = fs;
                if (fc is Level l) big.Foreground = Ui.Color(l);
            }
            if (live is not null) updates.Add(x => { var (b, s) = live(x); big.Text = b; sub.Text = s; });

            var btn = new Button { Content = sp, Style = (Style)Application.Current.FindResource("Tile") };
            System.Windows.Automation.AutomationProperties.SetName(btn, label);
            btn.Click += (_, _) => open(page);
            grid.Children.Add(btn);
        }

        var ram = hw?.FirstOrDefault(h => h.Kind == "memory");
        int drives = hw?.Count(h => h.Kind == "disk") ?? 0;
        Tile("cpu", L.T("CPU temperature", "Suhu CPU"), "hw:cpu", Check("Temperature"),
            x => (N(x.Values[0][0], "0", " °C"), x.Values[0][0] is null
                ? L.T("Needs admin + PawnIO", "Butuh admin + PawnIO")
                : L.T($"{N(x.Values[1][0], "0", " %")} load", $"beban {N(x.Values[1][0], "0", " %")}")), null);
        Tile("gpu", L.T("GPU temperature", "Suhu GPU"), "hw:gpu", null,
            x => (N(x.Values[0][1], "0", " °C"), L.T($"{N(x.Values[1][1], "0", " %")} load", $"beban {N(x.Values[1][1], "0", " %")}")), null);
        Tile("memory", L.T("RAM in use", "RAM terpakai"), "hw:memory", null,
            x => (N(x.Values[4][0], "0", " %"), ram?.Headline ?? ""), null);
        var storage = Check("Storage");
        Tile("storage", L.T("Storage", "Penyimpanan"), "hw:storage", storage, null,
            storage switch
            {
                // A status word that fits the tile; "not readable" says why underneath instead
                Level.Unknown => ("–", L.T("Needs admin rights", "Butuh hak admin"), null),
                Level sl => (LevelText.Label(sl), L.T(drives == 1 ? "1 drive" : $"{drives} drives", $"{drives} drive"), sl == Level.Ok ? null : sl),
                null => ("…", L.T(drives == 1 ? "1 drive" : $"{drives} drives", $"{drives} drive"), null),
            });
        var logLevels = MainWindow.LogChecks.Select(n => (Name: n, Level: Check(n))).ToList();
        int issues = logLevels.Count(x => x.Level is Level.Warn or Level.Bad);
        var worst = logLevels.Select(x => x.Level).OfType<Level>().DefaultIfEmpty(Level.Unknown).Aggregate(LevelText.Max);
        Tile("logs", L.T("Logs", "Log"), "Checks", logLevels.Any(x => x.Level is not null) ? worst : null, null,
            (scanning || logLevels.All(x => x.Level is null) ? "…" : issues == 0 ? L.T("All clear", "Aman") : L.T(issues == 1 ? "1 issue" : $"{issues} issues", $"{issues} masalah"),
             string.Join(", ", logLevels.Where(x => x.Level is Level.Warn or Level.Bad).Select(x => Scanner.Title(x.Name))) is { Length: > 0 } names ? names : L.T("Event Log, BSOD, Drivers", "Event Log, BSOD, Driver"),
             issues == 0 ? null : worst));

        refresh = () => { if (samples.Count > 0) foreach (var u in updates) u(samples[^1]); };
        refresh();
        return grid;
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
