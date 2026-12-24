using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>
/// Hardware page: a box per component (key specs, live numbers and a small live chart), then a detail page with
/// a spec table (like CPU-Z) and every sensor with Now/Min/Max/Average (like HWiNFO).
/// Refresh: called every second by the monitor loop; only the number texts change, the layout is not rebuilt.
/// </summary>
static class HardwarePage
{
    // ---------------- Box grid ----------------

    /// <summary>
    /// The part boxes. Each box: badge, name, key specs, live numbers, then a small live chart that takes the rest of
    /// the box (MainWindow sizes the grid to the window, so the boxes fit without scrolling).
    /// A chart with no readings collapses to one line saying why.
    /// </summary>
    public static FrameworkElement Boxes(IReadOnlyList<HwComponent>? hw, int columns, IReadOnlyList<LiveSample> samples, Func<TimeSpan> range, Action<string> open, out Action refresh)
    {
        if (hw is null)
        {
            refresh = () => { };
            return Ui.Card(Ui.T(L.T("Reading your hardware…", "Membaca hardware…"), 13, Ui.Muted));
        }

        var grid = new UniformGrid { Columns = columns };
        var live = new List<(TextBlock Text, Func<LiveSample, string?> Value)>();
        var charts = new List<(LiveChart Chart, LiveView View, string Kind, TextBlock Caption, UIElement Empty)>();
        foreach (var c in hw)
        {
            var dock = new DockPanel { LastChildFill = true };
            var top = new StackPanel();
            DockPanel.SetDock(top, Dock.Top);
            dock.Children.Add(top);

            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var badge = Badge(c.Kind, out string badgeText);
            DockPanel.SetDock(badge, Dock.Left);
            head.Children.Add(badge);
            if (c.Status is Level lv && lv != Level.Ok)
            {
                var pill = Ui.Pill(lv);
                DockPanel.SetDock(pill, Dock.Right);
                head.Children.Add(pill);
            }
            // "CPU  CPU" says nothing twice: the title only shows when it adds something (Memory, Disk 0…)
            if (!string.Equals(c.Title, badgeText, StringComparison.OrdinalIgnoreCase))
            {
                var title = Ui.T(c.Title, 12.5, Ui.Accent2, FontWeights.SemiBold, new Thickness(10, 0, 0, 0), wrap: false);
                title.VerticalAlignment = VerticalAlignment.Center;
                head.Children.Add(title);
            }
            top.Children.Add(head);

            var headline = Ui.T(c.Headline, 14.5, weight: FontWeights.SemiBold, wrap: false);
            headline.TextTrimming = TextTrimming.CharacterEllipsis;
            headline.ToolTip = c.Headline;
            top.Children.Add(headline);
            foreach (var s in c.Summary.Take(2))
            {
                var t = Ui.T(s, 12.5, Ui.Muted, margin: new Thickness(0, 2, 0, 0), wrap: false);
                t.TextTrimming = TextTrimming.CharacterEllipsis;
                top.Children.Add(t);
            }

            if (LiveLine(c.Key) is { } value)
            {
                var t = Ui.T("", 13, Ui.Text, FontWeights.SemiBold, new Thickness(0, 8, 0, 0), wrap: false);
                live.Add((t, value));
                top.Children.Add(t);
            }

            if (LiveMonitor.BoxChart(c.Kind) is { } view)
            {
                // Caption: which line the chart draws, in its colour, and over how long
                var def = LiveMonitor.Charts[view.Chart];
                var cap = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                foreach (int s in view.Series)
                    cap.Children.Add(new System.Windows.Shapes.Rectangle
                    {
                        Width = 10, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = Ui.B(def.Series[s].Color),
                        Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center,
                    });
                var capText = Ui.T("", 11.5, Ui.Muted, wrap: false);
                cap.Children.Add(capText);
                top.Children.Add(cap);

                var empty = Ui.T(c.Kind == "cpu"
                        ? L.T("No live reading. Needs admin rights and PawnIO.", "Belum ada data live. Butuh hak admin dan PawnIO.")
                        : L.T("No live reading from this sensor.", "Sensor ini belum mengirim data live."),
                    12, Ui.Muted, margin: new Thickness(0, 4, 0, 0));
                empty.Visibility = Visibility.Collapsed;
                DockPanel.SetDock(empty, Dock.Top);
                dock.Children.Add(empty);

                var chart = new LiveChart(view.Chart, samples, view.Series) { Compact = true, MinHeight = 44, Margin = new Thickness(-6, 4, 0, 0) };
                charts.Add((chart, view, c.Kind, capText, empty));
                dock.Children.Add(chart);
            }
            else dock.Children.Add(new Border()); // fills the rest so the text stays at the top

            var b = new Button { Content = dock, Style = (Style)Application.Current.FindResource("Tile") };
            System.Windows.Automation.AutomationProperties.SetName(b, $"{c.Title}: {c.Headline}");
            string key = c.Key;
            b.Click += (_, _) => open(key);
            grid.Children.Add(b);
        }

        refresh = () =>
        {
            var r = range();
            foreach (var (chart, view, kind, caption, empty) in charts)
            {
                caption.Text = $"{Caption(kind)} · " + L.T($"last {r.TotalMinutes:0} min", $"{r.TotalMinutes:0} menit terakhir");
                bool any = false;
                for (int i = samples.Count - 1; i >= 0 && i >= samples.Count - 120 && !any; i--)
                    foreach (int s in view.Series) if (samples[i].Values[view.Chart][s] is not null) { any = true; break; }
                bool show = any || samples.Count == 0;
                chart.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                caption.Parent.SetValue(UIElement.VisibilityProperty, show ? Visibility.Visible : Visibility.Collapsed);
                empty.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
                chart.Range = r;
                chart.InvalidateVisual();
            }
            if (samples.Count == 0) return;
            var last = samples[^1];
            foreach (var (text, value) in live) text.Text = value(last) ?? "";
        };
        refresh();
        return grid;
    }
    static string Caption(string kind) => kind switch
    {
        "cpu" => L.T("CPU temperature", "Suhu CPU"),
        "gpu" => L.T("GPU temperature", "Suhu GPU"),
        "memory" => L.T("RAM in use", "RAM terpakai"),
        "board" => L.T("Motherboard fan", "Kipas motherboard"),
        "network" => L.T("Download / upload", "Unduh / unggah"),
        _ => "",
    };

    /// <summary>Live numbers in a box, taken from the same once-a-second readings as the charts.</summary>
    static Func<LiveSample, string?>? LiveLine(string key)
    {
        static string N(float? v, string fmt, string unit) => (v is float f ? f.ToString(fmt) : "–") + unit;
        return key switch
        {
            "cpu" => s => $"{N(s.Values[0][0], "0", " °C")}   {N(s.Values[2][0], "N0", " MHz")}   {N(s.Values[1][0], "0", " %")}",
            "gpu" => s => $"{N(s.Values[0][1], "0", " °C")}   {N(s.Values[2][1], "N0", " MHz")}   {N(s.Values[1][1], "0", " %")}",
            "memory" => s => L.T($"{N(s.Values[4][0], "0", " %")} in use", $"{N(s.Values[4][0], "0", " %")} terpakai"),
            "board" => s => s.Values[5][0] is null ? null : L.T($"Fan {N(s.Values[5][0], "N0", " RPM")}", $"Kipas {N(s.Values[5][0], "N0", " RPM")}"),
            "network" => s => $"↓ {N(s.Values[7][0], "0.0", " Mbps")}   ↑ {N(s.Values[7][1], "0.0", " Mbps")}",
            _ => null,
        };
    }

    /// <summary>Short component label (CPU, MB, RAM…) in an accent box: easy to spot, no icon font needed.</summary>
    static Border Badge(string kind, out string text)
    {
        text = kind switch
        {
            "cpu" => "CPU", "board" => "MB", "memory" => "RAM", "gpu" => "GPU", "disk" => "SSD",
            "network" => "NET", "os" => "OS", _ => "?",
        };
        return new()
        {
        Background = Theme.P.NavSelected,
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(7, 2, 7, 2),
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
        Child = Ui.T(text, 11, Ui.Accent, FontWeights.Bold, wrap: false),
        };
    }

    // ---------------- Detail ----------------

    /// <param name="wide">Window wide enough: specs on the left, sensors on the right (less scrolling).</param>
    public static UIElement Detail(HwComponent c, SensorStats stats, bool wide, out Action refresh)
    {
        var page = new Grid();
        page.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Place(UIElement card, int index)
        {
            if (wide)
            {
                if (index == 1) page.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
                Grid.SetColumn(card, index);
                if (card is FrameworkElement fe) { fe.VerticalAlignment = VerticalAlignment.Top; if (index == 1) fe.Margin = new Thickness(10, fe.Margin.Top, 0, fe.Margin.Bottom); }
            }
            else
            {
                page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(card, index);
            }
            page.Children.Add(card);
        }

        var specs = new StackPanel();
        specs.Children.Add(Ui.T(L.T("Specifications", "Spesifikasi"), 13.5, Ui.Accent2, FontWeights.SemiBold, new Thickness(0, 0, 0, 4)));
        specs.Children.Add(MainWindow.RowsGrid(c.Specs, wide ? 130 : 230));
        var copy = new Button
        {
            Content = L.T("Copy all", "Salin semua"), Style = (Style)Application.Current.FindResource("GhostButton"),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0),
        };
        copy.Click += (_, _) =>
        {
            Clipboard.SetText(CopyText(c, stats));
            copy.Content = L.T("Copied ✓", "Tersalin ✓");
        };
        specs.Children.Add(copy);
        Place(Ui.Card(specs), 0);

        // Boxes without live sensors (drives, network, Windows): specs only
        if (c.Key is not ("cpu" or "board" or "memory" or "gpu"))
        {
            refresh = () => { };
            return page;
        }

        var host = new StackPanel();
        Place(Ui.Card(host), 1);
        var cells = new Dictionary<string, TextBlock[]>();
        int shown = -1;

        void Build(IReadOnlyList<SensorStats.Stat> list)
        {
            host.Children.Clear();
            cells.Clear();
            shown = list.Count;
            host.Children.Add(Ui.T(L.T("Sensors", "Sensor"), 13.5, Ui.Accent2, FontWeights.SemiBold, new Thickness(0, 0, 0, 2)));
            host.Children.Add(Ui.T(L.T("Min, max and average since Nyanitor was opened.", "Min, maks, dan rata-rata sejak Nyanitor dibuka."), 12, Ui.Muted, margin: new Thickness(0, 0, 0, 8)));
            if (list.Count == 0)
            {
                host.Children.Add(Ui.T(L.T("No sensors readable yet. Some need administrator rights or PawnIO.", "Belum ada sensor terbaca. Sebagian butuh hak administrator atau PawnIO."), 13, Ui.Muted));
                return;
            }
            foreach (var group in list.GroupBy(s => s.Kind).OrderBy(g => g.Key))
            {
                var g = new Grid { Margin = new Thickness(0, 6, 0, 8) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
                for (int i = 0; i < 4; i++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(wide ? 62 : 80) });

                int row = 0;
                void Cell(UIElement e, int col)
                {
                    Grid.SetRow(e, row);
                    Grid.SetColumn(e, col);
                    g.Children.Add(e);
                }
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Cell(Ui.T($"{SensorStats.KindName(group.Key)}  {SensorStats.Unit(group.Key)}".Trim(), 12.5, Ui.Text, FontWeights.SemiBold, wrap: false), 0);
                string[] heads = [L.T("Now", "Sekarang"), "Min", L.T("Max", "Maks"), L.T("Average", "Rata-rata")];
                for (int i = 0; i < 4; i++) Cell(Right(Ui.T(heads[i], 12, Ui.Muted, wrap: false)), i + 1);

                foreach (var s in group)
                {
                    row++;
                    g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var line = new Border { BorderBrush = Ui.Divider, BorderThickness = new Thickness(0, 1, 0, 0) };
                    Grid.SetColumnSpan(line, 5);
                    Cell(line, 0);
                    var name = Ui.T(s.Name, 12.5, Ui.Muted, margin: new Thickness(0, 3, 8, 3), wrap: false);
                    name.TextTrimming = TextTrimming.CharacterEllipsis;
                    name.ToolTip = s.Name;
                    Cell(name, 0);
                    var tb = new TextBlock[4];
                    for (int i = 0; i < 4; i++)
                    {
                        tb[i] = Right(Ui.T("", 12.5, i == 0 ? Ui.Text : Ui.Muted, i == 0 ? FontWeights.SemiBold : FontWeights.Normal, new Thickness(0, 3, 0, 3), wrap: false));
                        Cell(tb[i], i + 1);
                    }
                    cells[s.Id] = tb;
                }
                host.Children.Add(g);
            }
        }

        refresh = () =>
        {
            var list = stats.For(c.Key);
            if (list.Count != shown) Build(list);
            foreach (var s in list)
            {
                if (!cells.TryGetValue(s.Id, out var tb)) continue;
                tb[0].Text = SensorStats.Format(s.Kind, s.Now);
                tb[1].Text = SensorStats.Format(s.Kind, s.Min);
                tb[2].Text = SensorStats.Format(s.Kind, s.Max);
                tb[3].Text = SensorStats.Format(s.Kind, s.Avg);
            }
        };
        refresh();
        return page;
    }

    static TextBlock Right(TextBlock t)
    {
        t.HorizontalAlignment = HorizontalAlignment.Right;
        return t;
    }

    /// <summary>Plain text to paste into a forum or chat.</summary>
    static string CopyText(HwComponent c, SensorStats stats)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{c.Title}: {c.Headline}");
        foreach (var r in c.Specs.Where(r => !r.Sub)) sb.AppendLine($"  {r.Label}: {r.Value}");
        var list = stats.For(c.Key);
        if (list.Count > 0)
        {
            sb.AppendLine(L.T("Sensors (now / min / max / avg):", "Sensor (sekarang / min / maks / rata-rata):"));
            foreach (var s in list)
                sb.AppendLine($"  {s.Name}: {SensorStats.Format(s.Kind, s.Now)} / {SensorStats.Format(s.Kind, s.Min)} / {SensorStats.Format(s.Kind, s.Max)} / {SensorStats.Format(s.Kind, s.Avg)} {SensorStats.Unit(s.Kind)}");
        }
        sb.AppendLine($"— {AppInfo.Name} {AppInfo.Version}");
        return sb.ToString();
    }
}
