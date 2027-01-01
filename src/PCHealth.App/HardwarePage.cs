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
    /// The Parts tab: one tree, like HWiNFO. The motherboard is the root; CPU, GPU, RAM, Storage (with its drives),
    /// Network and Windows hang under it. Each row: badge, name, short specs, live numbers and a sparkline.
    /// Click a row for that part's page. Narrow window: no sparkline, live numbers under the name.
    /// </summary>
    public static FrameworkElement Boxes(IReadOnlyList<HwComponent>? hw, int columns, IReadOnlyList<LiveSample> samples, Func<TimeSpan> range, Action<string> open, out Action refresh)
    {
        if (hw is null)
        {
            refresh = () => { };
            return Ui.Card(Ui.T(L.T("Reading your hardware…", "Membaca hardware…"), 13, Ui.Muted));
        }

        bool narrow = columns <= 1;
        var live = new List<(TextBlock Text, Func<LiveSample, string?> Value)>();
        var sparks = new List<LiveChart>();
        var list = new StackPanel();

        // Tree order: motherboard on top, then the parts on it
        string[] order = ["cpu", "gpu", "memory", "storage", "network", "os"];
        var board = hw.FirstOrDefault(h => h.Kind == "board");
        var drives = hw.Where(h => h.Kind == "disk").ToArray();
        var children = hw.Where(h => h.Kind is not ("board" or "disk"))
            .Select(h => (Kind: h.Kind, Part: (HwComponent?)h))
            .Concat(drives.Length > 0 ? [("storage", null)] : [])
            .OrderBy(x => Array.IndexOf(order, x.Kind) is var i && i >= 0 ? i : order.Length)
            .ToList();

        int depth = 0;
        if (board is not null)
        {
            list.Children.Add(Row(board.Kind, board.Headline, board.Summary, board.Status, board.Key, [], false, isRoot: true));
            depth = 1;
        }
        for (int i = 0; i < children.Count; i++)
        {
            bool last = i == children.Count - 1;
            var (kind, part) = children[i];
            bool[] guides = depth == 0 ? [] : [];
            if (part is not null)
            {
                list.Children.Add(Row(kind, part.Headline, part.Summary, part.Status, part.Key, guides, last, isRoot: depth == 0));
                continue;
            }
            // Storage: a group row, then one row per drive one level deeper
            var worst = drives.Select(d => d.Status).OfType<Level>().DefaultIfEmpty(Level.Ok).Aggregate(LevelText.Max);
            list.Children.Add(Row("storage", L.T("Storage", "Penyimpanan"),
                [L.T(drives.Length == 1 ? "1 drive" : $"{drives.Length} drives", $"{drives.Length} drive")],
                worst == Level.Ok ? null : worst, null, guides, last, isRoot: depth == 0));
            for (int d = 0; d < drives.Length; d++)
                list.Children.Add(Row("disk", drives[d].Headline, drives[d].Summary, drives[d].Status, drives[d].Key,
                    depth == 0 ? [] : [!last], d == drives.Length - 1, isRoot: false, level: depth + 1));
        }

        FrameworkElement Row(string kind, string name, IReadOnlyList<string> summary, Level? status, string? key, bool[] guides, bool last, bool isRoot, int level = -1)
        {
            if (level < 0) level = isRoot ? 0 : 1;
            var content = new Grid { MinHeight = 46 };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });                 // badge
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // name + specs
            if (!narrow)
            {
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });           // live numbers
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });           // sparkline
            }
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });                   // status + chevron

            // Our own pixel icon for the kind of part (not vendor logos), on the accent tile
            Badge(kind == "storage" ? "disk" : kind, out string label);
            var badge = new Border
            {
                Background = Theme.P.NavSelected, CornerRadius = new CornerRadius(12), Width = 34, Height = 30,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Child = PartIcon.Create(kind, 16, Ui.Accent), ToolTip = label,
            };
            content.Children.Add(badge);

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            var title = Ui.T(name, isRoot ? 14.5 : 13.5, Ui.Text, FontWeights.SemiBold, wrap: false);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.ToolTip = name;
            text.Children.Add(title);
            var sub = Ui.T(string.Join(" · ", summary.Take(2)), 12, Ui.Muted, wrap: false);
            sub.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(sub);
            Grid.SetColumn(text, 1);
            content.Children.Add(text);

            if (LiveLine(kind) is { } value)
            {
                var t = Ui.T("", 13, Ui.Text, FontWeights.SemiBold, wrap: false);
                t.VerticalAlignment = VerticalAlignment.Center;
                live.Add((t, value));
                if (narrow) { t.Margin = new Thickness(0, 2, 0, 0); text.Children.Add(t); }
                else { Grid.SetColumn(t, 2); content.Children.Add(t); }
            }

            if (!narrow && LiveMonitor.BoxChart(kind) is { } view)
            {
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
                var chart = new LiveChart(view.Chart, samples, view.Series) { Spark = true, Height = 30, MinHeight = 30 };
                sparks.Add(chart);
                sp.Children.Add(chart);
                var cap = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 1, 0, 0) };
                var def = LiveMonitor.Charts[view.Chart];
                foreach (int s in view.Series)
                    cap.Children.Add(new System.Windows.Shapes.Rectangle
                    {
                        Width = 8, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = Ui.B(def.Series[s].Color),
                        Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
                    });
                cap.Children.Add(Ui.T(Caption(kind), 10.5, Ui.Muted, wrap: false));
                sp.Children.Add(cap);
                Grid.SetColumn(sp, 3);
                content.Children.Add(sp);
            }

            var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (status is Level lv && lv != Level.Ok) end.Children.Add(Ui.Pill(lv));
            if (key is not null) { var chev = Ui.Glyph("\uE76C", 10, Ui.Faint); chev.Margin = new Thickness(10, 0, 2, 0); chev.VerticalAlignment = VerticalAlignment.Center; end.Children.Add(chev); }
            else end.Children.Add(new Border { Width = 22 });
            Grid.SetColumn(end, narrow ? 2 : 4);
            content.Children.Add(end);

            // The row: tree lines on the left (they run the full height, so rows join up), then the clickable part
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(level * 22) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            if (level > 0) row.Children.Add(new TreeLines(guides, last, 22));
            FrameworkElement body;
            if (key is not null)
            {
                var b = new Button { Content = content, Style = (Style)Application.Current.FindResource("NavItem"), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0) };
                System.Windows.Automation.AutomationProperties.SetName(b, name);
                string k = key;
                b.Click += (_, _) => open(k);
                body = b;
            }
            else body = new Border { Child = content, Padding = new Thickness(8, 5, 8, 5) };
            Grid.SetColumn(body, 1);
            row.Children.Add(body);
            return row;
        }

        refresh = () =>
        {
            var r = range();
            foreach (var chart in sparks) { chart.Range = r; chart.InvalidateVisual(); }
            if (samples.Count == 0) return;
            var lastSample = samples[^1];
            foreach (var (text, value) in live) text.Text = value(lastSample) ?? "";
        };
        refresh();
        return Ui.Card(list);
    }

    /// <summary>
    /// The lines of the tree in front of a row: a vertical guide for every open branch above it, then this row's
    /// own elbow (├ or └). Drawn for the full row height so the rows join into one tree.
    /// </summary>
    internal sealed class TreeLines(bool[] guides, bool last, double step) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var pen = new Pen(Ui.Faint, 1);
            double h = ActualHeight, mid = Math.Round(h / 2) + 0.5;
            for (int i = 0; i < guides.Length; i++)
                if (guides[i]) { double gx = Math.Round(i * step + step / 2) + 0.5; dc.DrawLine(pen, new Point(gx, 0), new Point(gx, h)); }
            double x = Math.Round(guides.Length * step + step / 2) + 0.5;
            dc.DrawLine(pen, new Point(x, 0), new Point(x, last ? mid : h));
            dc.DrawLine(pen, new Point(x, mid), new Point(x + 10, mid));
        }
    }
    static string Caption(string kind) => kind switch
    {
        "cpu" => L.T("CPU temperature", "Suhu CPU"),
        "gpu" => L.T("GPU temperature", "Suhu GPU"),
        "memory" => L.T("RAM in use", "RAM terpakai"),
        "board" => L.T("Motherboard fan", "Kipas motherboard"),
        "network" => L.T("Download / upload", "Unduh / unggah"),
        "storage" => L.T("Read / write, all drives", "Baca / tulis, semua drive"),
        _ => "",
    };

    /// <summary>Live numbers in a box, taken from the same once-a-second readings as the charts.</summary>
    static Func<LiveSample, string?>? LiveLine(string key)
    {
        static string N(float? v, string fmt, string unit) => (v is float f ? f.ToString(fmt) : "–") + unit;
        return key switch
        {
            "storage" => s => L.T($"Read {N(s.Values[6][0], "0.0", " MB/s")}   Write {N(s.Values[6][1], "0.0", " MB/s")}", $"Baca {N(s.Values[6][0], "0.0", " MB/s")}   Tulis {N(s.Values[6][1], "0.0", " MB/s")}"),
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
            "cpu" => "CPU", "board" => "MB", "memory" => "RAM", "gpu" => "GPU", "disk" => "DISK",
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
