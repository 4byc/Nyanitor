using System.Windows;
using System.Windows.Controls;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>
/// Overview = the dashboard: (1) a wide tile with Nya and the verdict, (2) live tiles (CPU, GPU, RAM, Storage, Logs,
/// Network) that open their page, (3) the few things worth doing. The details live in Hardware and Logs, not here.
/// </summary>
static class OverviewPage
{
    const int MaxUrgent = 3;

    /// <param name="enterDelay">When the page is being opened: how long until its parts come in. Otherwise null.</param>
    public static UIElement Build(Summary? s, IReadOnlyDictionary<string, CheckResult> results,
                                  bool scanning, string? scanningCheck, string? scanTime, Action<string> open,
                                  IReadOnlyList<HwComponent>? hw, IReadOnlyList<LiveSample> samples, int? enterDelay, out Action refresh, out UIElement nya)
    {
        var page = new StackPanel();
        var grid = new TileGrid();
        grid.Add(Hero(s, scanning, scanningCheck, scanTime, open, out nya), wide: true);
        AddTiles(grid, results, scanning, hw, samples, enterDelay, open, out refresh);
        page.Children.Add(grid);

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

    /// <summary>A tile: small name on top, a picture, and a line below it.</summary>
    static TextBlock Tile(TileGrid grid, string name, FrameworkElement picture, string text, Level? health, Action open)
    {
        var head = new DockPanel();
        if (health is Level h && h != Level.Ok)
        {
            var dot = Ui.Dot(h, 9);
            dot.ToolTip = LevelText.Label(h);
            DockPanel.SetDock(dot, Dock.Right);
            head.Children.Add(dot);
        }
        head.Children.Add(Ui.T(name, 15, weight: FontWeights.SemiBold, wrap: false));
        var line = Ui.T(text, 12.5, Ui.Muted, wrap: false);
        line.HorizontalAlignment = HorizontalAlignment.Center;
        var body = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(line, Dock.Bottom);
        body.Children.Add(head);
        body.Children.Add(line);
        picture.Margin = new Thickness(0, 8, 0, 8);
        body.Children.Add(picture);
        grid.Add(Button(body, name, picture, open));
        return line;
    }

    static Button Button(UIElement body, string name, UIElement picture, Action open)
    {
        var b = Motion.Press(new Button { Content = body, Style = (Style)Application.Current.FindResource("Tile"), Margin = new Thickness(0) }, hover: 1.025);
        b.MouseEnter += (_, _) => Motion.Size(picture, 1.07, 320);
        b.MouseLeave += (_, _) => Motion.Size(picture, 1, 260);
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += (_, _) => open();
        return b;
    }

    /// <summary>The live numbers are updated every second through <paramref name="refresh"/>.</summary>
    static void AddTiles(TileGrid grid, IReadOnlyDictionary<string, CheckResult> results, bool scanning, IReadOnlyList<HwComponent>? hw,
                         IReadOnlyList<LiveSample> samples, int? enterDelay, Action<string> open, out Action refresh)
    {
        var updates = new List<Action<LiveSample>>();
        bool first = true;
        static string N(float? v, string fmt, string unit) => v is float f ? f.ToString(fmt) + unit : "–";
        Level? Check(string name) => !scanning && results.TryGetValue(name, out var r) ? r.Level : null;

        void Ring(string name, string page, Level? health, Func<LiveSample, (float? Value, string Unit, string Line)> read)
        {
            var gauge = new Gauge();
            if (health is Level.Warn or Level.Bad) gauge.Color = Ui.Color(health.Value);
            var line = Tile(grid, name, gauge, "", health, () => open(page));
            updates.Add(x =>
            {
                var (value, unit, text) = read(x);
                // The first value shows at once when the page is only drawn again
                gauge.Show(N(value, "0", unit), (value ?? 0) / 100, first ? enterDelay + 200 : 0);
                line.Text = text;
            });
        }

        var ram = hw?.FirstOrDefault(h => h.Kind == "memory");
        int drives = hw?.Count(h => h.Kind == "disk") ?? 0;
        Ring(L.T("CPU temperature", "Suhu CPU"), "hw:cpu", Check("Temperature"), x => (x.Values[0][0], "°", x.Values[0][0] is null
            ? L.T("Needs admin + PawnIO", "Butuh admin + PawnIO")
            : L.T($"{N(x.Values[1][0], "0", " %")} load", $"Beban {N(x.Values[1][0], "0", " %")}")));
        Ring(L.T("GPU temperature", "Suhu GPU"), "hw:gpu", null, x => (x.Values[0][1], "°", L.T($"{N(x.Values[1][1], "0", " %")} load", $"Beban {N(x.Values[1][1], "0", " %")}")));
        Ring(L.T("RAM in use", "RAM terpakai"), "hw:memory", null, x => (x.Values[4][0], "%", ram?.Headline ?? ""));

        FrameworkElement Sign(string kind, Level? level) => new Viewbox { Child = new Stage(PartIcon.Create(kind, 46, Ui.Accent), 112, Theme.P.NavSelected, speed: 6, drift: 2).With(level, 28) };
        var storage = Check("Storage");
        string count = L.T(drives == 1 ? "1 drive" : $"{drives} drives", $"{drives} drive");
        // "Not readable" says why instead
        Tile(grid, L.T("Storage", "Penyimpanan"), Sign("disk", storage),
             storage switch { null => count, Level.Unknown => L.T("Needs admin rights", "Butuh hak admin"), Level sl => $"{LevelText.Label(sl)} · {count}" }, null, () => open("hw:storage"));

        var logs = MainWindow.LogChecks.Select(n => (Name: n, Level: Check(n))).ToList();
        int issues = logs.Count(x => x.Level is Level.Warn or Level.Bad);
        Level? worst = logs.Any(x => x.Level is not null) ? logs.Select(x => x.Level).OfType<Level>().Aggregate(LevelText.Max) : null;
        Tile(grid, L.T("Logs", "Log"), Sign("logs", worst),
             worst is null ? "…" : issues == 0 ? L.T("All clear", "Aman")
                : L.T(issues == 1 ? "1 issue" : $"{issues} issues", $"{issues} masalah") + " · " + string.Join(", ", logs.Where(x => x.Level is Level.Warn or Level.Bad).Select(x => Scanner.Title(x.Name))),
             null, () => open("Checks"));

        var view = LiveMonitor.BoxChart("network")!;
        var chart = new LiveChart(view.Chart, samples, view.Series) { Spark = true, Range = TimeSpan.FromMinutes(1) };
        string network = hw?.FirstOrDefault(h => h.Kind == "network")?.Key is { } key ? "hw:" + key : "Hardware";
        var speed = Tile(grid, L.T("Network", "Jaringan"), chart, "", null, () => open(network));
        updates.Add(x =>
        {
            speed.Text = $"↓ {N(x.Values[7][0], "0.0", "")}   ↑ {N(x.Values[7][1], "0.0", "")} Mbps";
            chart.InvalidateVisual();
        });

        refresh = () =>
        {
            if (samples.Count == 0) return;
            foreach (var u in updates) u(samples[^1]);
            first = false;
        };
        refresh();
    }

    static Button Hero(Summary? s, bool scanning, string? scanningCheck, string? scanTime, Action<string> open, out UIElement face)
    {
        var level = s?.Level ?? Level.Unknown;
        string title = s?.Title ?? (scanning ? L.T($"Scanning {Scanner.Title(scanningCheck)}…", $"Memindai {Scanner.Title(scanningCheck)}…") : L.T("Not scanned yet", "Belum dipindai"));
        string detail = s?.Detail ?? L.T("This takes about a minute. The live numbers keep running.", "Butuh sekitar satu menit. Angka live tetap berjalan.");

        // Janitor Nya with a status icon in the corner (the icon stays: readable without telling colors apart)
        var mood = Nya.MoodFor(s?.Level, scanning || s is null);
        face = NyaView.Face(mood, 84);
        var stage = new Stage((FrameworkElement)face, 148, Theme.P.AccentSoft, speed: scanning ? 40 : 9).With(s?.Level, 32);
        stage.Margin = new Thickness(-4, 0, 18, 0);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.T(title, 21, Ui.Color(level), FontWeights.SemiBold));
        var about = Ui.T(detail, 13, margin: new Thickness(0, 5, 0, 0));
        (about.MaxHeight, about.TextTrimming, about.ToolTip) = (54, TextTrimming.CharacterEllipsis, detail);
        text.Children.Add(about);
        var says = Ui.T("“" + Nya.Say(mood, (scanTime ?? "").Sum(ch => ch)) + "”", 12.5, Ui.Accent, margin: new Thickness(0, 7, 0, 0));
        says.FontStyle = FontStyles.Italic;
        text.Children.Add(says);

        var body = new DockPanel();
        DockPanel.SetDock(stage, Dock.Left);
        body.Children.Add(stage);
        body.Children.Add(text);
        var b = Button(body, title, stage, () => open("Advice"));
        (b.Background, b.BorderBrush) = (Ui.Soft(level), Ui.Soft(level));
        return b;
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
