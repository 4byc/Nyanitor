using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using PCHealth.Core;

namespace Nyanitor.Linux;

/// <summary>Everything the pages show. The window changes it and draws the page again.</summary>
sealed class State
{
    public readonly Dictionary<string, CheckResult> Results = [];
    public readonly List<LiveNow> Live = [];
    public SensorStats Stats = new();
    public IReadOnlyList<HwComponent> Hardware = [];
    public Summary? Summary;
    public string? Scanning = "";  // the check that runs now; null when the scan is done
    public DateTime? ScanTime;
    public AdminData? Admin;
    public string? AdminNote;      // why asking for admin rights didn't work
    public bool Asking;
    public UpdateCheck.Release? Update; // a newer version than this one

    /// <summary>Something wasn't readable, and admin rights would help.</summary>
    public bool NeedsAdmin => Admin is null && Scanning is null && (HasRealDrives || Results.GetValueOrDefault("Event Log")?.Level == Level.Unknown);
    bool HasRealDrives => Hardware.Any(h => h.Kind == "disk" && !h.Summary[0].StartsWith("Virtual") && !h.Summary[0].StartsWith("USB") && !h.Summary[0].StartsWith("SD "));
}

/// <summary>Builds the pages. Each returns its parts from top to bottom; refresh runs once a second for the live numbers.</summary>
sealed class Pages(State s, Action<string> open, Action askAdmin)
{
    public static readonly string[] LogChecks = ["Event Log", "Drivers", "Crashes"];

    static string N(float? v, string unit, string format = "0") => v is { } f ? f.ToString(format) + unit : "–";

    public (string Title, List<Control> Parts, Action? Refresh) Build(string page)
    {
        List<Control> parts = [];
        Action? refresh = null;
        string title;
        switch (page)
        {
            case "Hardware":
                title = "Hardware";
                parts.Add(HardwareGrid(s.Hardware));
                break;
            case "Storage":
                title = L.T("Storage", "Penyimpanan");
                AddAdmin(parts);
                Storage(parts);
                break;
            case "Logs":
                title = L.T("Logs", "Log");
                AddAdmin(parts);
                foreach (var n in LogChecks.Prepend("Temperature")) parts.Add(Check(n));
                break;
            case "Advice":
                title = L.T("What to do", "Yang perlu dilakukan");
                Advice(parts);
                break;
            case var p when p.StartsWith("hw:") && s.Hardware.FirstOrDefault(h => h.Key == p[3..]) is { } h:
                title = h.Title;
                refresh = Part(parts, h);
                break;
            case var p when p.StartsWith("drive:") && StorageCheck.Last.FirstOrDefault(d => d.Number.ToString() == p[6..]) is { } d:
                title = d.Model;
                DrivePage(parts, d);
                break;
            default:
                title = L.T("Overview", "Ringkasan");
                refresh = Overview(parts);
                break;
        }
        return (title, parts, refresh);
    }

    void AddUpdate(List<Control> parts)
    {
        if (s.Update is not { } u) return;
        var note = Ui.T(L.T($"You have {AppInfo.Version}. Download the new AppImage; your settings stay.", $"Kamu memakai {AppInfo.Version}. Unduh AppImage yang baru; pengaturanmu tetap aman."), 12.5, Look.P.Muted);
        var text = Ui.Stack(3, Ui.T(L.T($"{AppInfo.Name} {u.Version} is available", $"{AppInfo.Name} {u.Version} sudah tersedia"), 14, bold: true), note);
        parts.Add(Ui.Card(Ui.Line(null, text, Ui.Primary(L.T("Download", "Unduh"), () => { if (Sys.Run("xdg-open", [u.Url], 5000) is not { Exit: 0 }) note.Text = u.Url; }))));
    }

    void AddAdmin(List<Control> parts)
    {
        if (!s.NeedsAdmin) return;
        var text = Ui.Stack(3, Ui.T(L.T("Drive health and the full system log need administrator rights", "Kesehatan drive dan log sistem lengkap butuh hak administrator"), 14, bold: true),
            Ui.T(s.AdminNote ?? L.T("Your system asks for your password. Nyanitor only reads, once, and changes nothing.", "Sistemmu akan meminta kata sandi. Nyanitor hanya membaca, sekali saja, dan tidak mengubah apa pun."), 12.5, s.AdminNote is null ? Look.P.Muted : Look.P.Warn));
        parts.Add(Ui.Card(Ui.Line(null, text, s.Asking ? Ui.T("…") : Ui.Primary(L.T("Read them", "Baca sekarang"), askAdmin))));
    }

    // ---------------- Overview ----------------

    Action Overview(List<Control> parts)
    {
        AddUpdate(parts);
        var grid = new TileGrid();
        var updates = new List<Action<LiveNow>>();
        Level? Of(string name) => s.Results.TryGetValue(name, out var r) ? r.Level : null;
        grid.Add(Hero(), wide: true);

        void Ring(string name, string page, Level? level, Func<LiveNow, (float? Value, string Unit, string Line)> read)
        {
            var gauge = new Gauge();
            if (level is Level.Warn or Level.Bad) gauge.Color = Ui.Color(level.Value);
            var line = Tile(grid, name, gauge, page);
            updates.Add(x =>
            {
                var (v, unit, text) = read(x);
                gauge.Show(N(v, unit), (v ?? 0) / 100);
                line.Text = text;
            });
        }

        string noSensor = L.T("No sensor found", "Sensor tidak ditemukan");
        Ring(L.T("CPU temperature", "Suhu CPU"), "hw:cpu", Of("Temperature"), x => (x.CpuTemperature, "°", x.CpuTemperature is null ? $"{noSensor} · {N(x.CpuLoad, " %")}" : L.T($"{N(x.CpuLoad, " %")} load", $"Beban {N(x.CpuLoad, " %")}")));
        Ring(L.T("GPU temperature", "Suhu GPU"), "hw:gpu", null, x => (x.GpuTemperature, "°", x.GpuTemperature is null ? noSensor : L.T($"{N(x.GpuLoad, " %")} load", $"Beban {N(x.GpuLoad, " %")}")));
        string ram = s.Hardware.FirstOrDefault(h => h.Kind == "memory")?.Headline ?? "";
        Ring(L.T("RAM in use", "RAM terpakai"), "hw:memory", null, x => (x.MemoryUsed, "%", ram));

        Viewbox Sign(string kind, Level? level) => new() { Child = new Stage(PartIcon.Create(kind, 50, Look.P.Accent), 112, Look.P.NavSelected, 30, 3).With(level, 28) };
        int drives = s.Hardware.Count(h => h.Kind == "disk");
        var storage = Of("Storage");
        Tile(grid, L.T("Storage", "Penyimpanan"), Sign("disk", storage), "Storage").Text =
            storage is null or Level.Unknown ? L.T(L.Count(drives, "drive"), $"{drives} drive") : $"{LevelText.Label(storage.Value)} · {L.T(L.Count(drives, "drive"), $"{drives} drive")}";

        var logs = LogChecks.Select(n => (Name: n, Level: Of(n))).ToList();
        var issues = logs.Where(x => x.Level is Level.Warn or Level.Bad).Select(x => Scanner.Title(x.Name)).ToList();
        Level? worst = logs.All(x => x.Level is null) ? null : issues.Count == 0 && logs.Any(x => x.Level == Level.Unknown) ? Level.Unknown : logs.Select(x => x.Level).OfType<Level>().Aggregate(LevelText.Max);
        Tile(grid, L.T("Logs", "Log"), Sign("logs", worst), "Logs").Text =
            worst is null ? "…" : issues.Count > 0 ? string.Join(", ", issues) : logs.Any(x => x.Level == Level.Unknown) ? L.T("Not fully readable", "Belum terbaca semua") : L.T("All clear", "Aman");

        var net = new Spark(() => s.Live, (x => x.Down, Look.P.Accent2), (x => x.Up, Look.P.Dark ? Look.P.Accent : Look.P.Muted));
        var speed = Tile(grid, L.T("Network", "Jaringan"), net, "hw:network");
        updates.Add(x =>
        {
            speed.Text = $"↓ {N(x.Down, "", "0.0")}   ↑ {N(x.Up, "", "0.0")} Mbps";
            net.InvalidateVisual();
        });

        parts.Add(grid);
        AddAdmin(parts);
        if (s.Summary is { } sum)
        {
            parts.Add(Ui.Label(L.T("What to do", "Yang perlu kamu lakukan")));
            var (top, more) = sum.Urgent(3);
            var list = new StackPanel();
            foreach (var a in top) list.Children.Add(ActionRow(a));
            if (top.Count == 0) list.Children.Add(Ui.T(sum.Level == Level.Ok ? L.T("Nothing urgent. Your PC doesn't need anything right now.", "Tidak ada yang mendesak. PC kamu tidak butuh apa-apa sekarang.")
                : L.T("Nothing urgent in what could be read.", "Tidak ada yang mendesak dari yang bisa dibaca."), 13.5, Look.P.Muted, margin: new Thickness(12, 10)));
            if (more > 0) list.Children.Add(new Tap(Ui.T(L.T(more == 1 ? "+1 more suggestion" : $"+{more} more suggestions", $"+{more} saran lain"), 13, Look.P.Accent, true), "more", () => open("Advice")));
            parts.Add(Ui.Card(list, padding: new Thickness(6)));
        }
        return () => { if (s.Live.Count > 0) foreach (var u in updates) u(s.Live[^1]); };
    }

    Tap ActionRow(SummaryAction a)
    {
        string check = Scanner.Names.FirstOrDefault(n => Scanner.Title(n) == a.Category) ?? "";
        var name = Ui.T(a.Category, 13.5, bold: true, wrap: false);
        name.Width = 108;
        return new Tap(Ui.Line(Ui.Across(12, Ui.Icon(a.Level), name), Ui.T(a.Text), Ui.T("›", 18, Look.P.Faint)), $"{a.Category}: {a.Text}", () => open(check == "Storage" ? "Storage" : "Logs"), padding: new Thickness(12, 10));
    }

    TextBlock Tile(TileGrid grid, string name, Control picture, string page)
    {
        var line = Ui.T("", 12.5, Look.P.Muted, wrap: false);
        line.HorizontalAlignment = HorizontalAlignment.Center;
        picture.Margin = new Thickness(0, 8);
        var body = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        Grid.SetRow(picture, 1);
        Grid.SetRow(line, 2);
        body.Children.AddRange([Ui.T(name, 15, bold: true, wrap: false), picture, line]);
        grid.Add(TileButton(body, name, page, Look.P.Card, Look.P.CardBorder));
        return line;
    }

    Tap TileButton(Control body, string name, string page, IBrush background, IBrush border) =>
        new(body, name, () => open(page), background, background, 22, new Thickness(18, 14), 1.025) { BorderBrush = border, BorderThickness = new Thickness(1), ClipToBounds = false };

    Tap Hero()
    {
        bool scanning = s.Scanning is not null;
        var level = s.Summary?.Level ?? Level.Unknown;
        var mood = Nya.MoodFor(s.Summary?.Level, scanning);
        string title = s.Summary?.Title ?? L.T($"Scanning {Scanner.Title(s.Scanning)}…", $"Memindai {Scanner.Title(s.Scanning)}…");
        string detail = s.Summary?.Detail ?? L.T("The live numbers keep running.", "Angka live tetap berjalan.");
        // The usual line for "unsure" offers to run as admin, which the Linux version never does
        string says = mood == Mood.Unsure ? L.T("I can't see everything from here. Want to unlock the rest below?", "Dari sini aku nggak bisa lihat semuanya. Mau buka sisanya di bawah?") : Nya.Say(mood, (int)((s.ScanTime?.Ticks ?? 0) / TimeSpan.TicksPerSecond % 1000));
        if (mood == Mood.Unsure && !s.NeedsAdmin) says = L.T("I looked everywhere I could. Some corners have no sensors.", "Semua yang bisa kulihat sudah kucek. Beberapa sudut tidak punya sensor.");
        var about = Ui.T(detail, 13, margin: new Thickness(0, 5, 0, 7));
        (about.MaxLines, about.TextTrimming) = (3, TextTrimming.CharacterEllipsis);
        var quote = Ui.T($"“{says}”", 12.5, Look.P.Accent);
        quote.FontStyle = FontStyle.Italic;
        var text = Ui.Stack(0, Ui.T(title, 21, Ui.Color(level), true), about, quote);
        text.VerticalAlignment = VerticalAlignment.Center;
        return TileButton(Ui.Line(new Stage(Ui.Nya(mood, 80), 148, Look.P.AccentSoft, scanning ? 40 : 9, always: true).With(s.Summary?.Level, 32), text, null, 18), title, "Advice", Ui.Soft(level), Ui.Soft(level));
    }

    void Advice(List<Control> parts)
    {
        AddAdmin(parts);
        if (s.Summary is not { } sum) { parts.Add(Ui.T(L.T("The scan is still running.", "Pemindaian masih berjalan."), fg: Look.P.Muted)); return; }
        parts.Add(Ui.Card(Ui.Line(Ui.Nya(Nya.MoodFor(sum.Level, false), 48), Ui.Stack(4, Ui.T(sum.Title, 18, Ui.Color(sum.Level), true), Ui.T(sum.Detail, 13, Look.P.Muted)), null)));
        if (sum.Actions.Count > 0) parts.Add(Ui.Card(Ui.Fill(new StackPanel(), sum.Actions.Select(ActionRow)), padding: new Thickness(6)));
    }

    // ---------------- Hardware ----------------

    CardGrid HardwareGrid(IReadOnlyList<HwComponent> all) => Ui.Fill(new CardGrid(300), all.Select(h =>
    {
        string title = h.Kind == "disk" ? h.Summary[0] : h.Title;
        var body = Ui.Line(Icon(h.Kind), Ui.Stack(3, Ui.T(title, 12.5, Look.P.Accent2, true, wrap: false), Ui.T(h.Headline, 15, bold: true),
            Ui.T(h.Kind == "disk" ? $"/dev/{h.Title}" : string.Join(" · ", h.Summary), 12.5, Look.P.Muted)), null, 14);
        return TileButton(body, $"{title}: {h.Headline}", "hw:" + h.Key, Look.P.Card, Look.P.CardBorder);
    }));

    static Border Icon(string kind) => new()
    {
        Width = 46, Height = 46, CornerRadius = new CornerRadius(15), Background = Look.P.NavSelected, VerticalAlignment = VerticalAlignment.Top,
        Child = new Panel { Children = { Centered(PartIcon.Create(kind, 20, Look.P.Accent)) } },
    };

    static T Centered<T>(T c) where T : Control { (c.HorizontalAlignment, c.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center); return c; }

    Action? Part(List<Control> parts, HwComponent h)
    {
        parts.Add(Ui.Card(Ui.Line(Icon(h.Kind), Ui.T(h.Headline, 18, bold: true), null, 14)));
        parts.Add(Ui.Card(Ui.Rows(h.Specs)));
        if (h.Kind == "disk")
        {
            if (StorageCheck.Last.FirstOrDefault(d => "disk:" + Drives.Read().ElementAtOrDefault(d.Number)?.Name == h.Key) is { } d) parts.Add(Right(Ui.Ghost(L.T("Health of this drive", "Kesehatan drive ini"), () => open($"drive:{d.Number}"))));
            return null;
        }
        if (h.Kind is not ("cpu" or "gpu" or "board" or "memory")) return null;

        var label = Ui.Label(L.T("Sensors since Nyanitor was opened", "Sensor sejak Nyanitor dibuka"));
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("*,66,66,66,72") };
        var card = Ui.Card(table);
        parts.AddRange([label, card]);
        var cells = new Dictionary<string, TextBlock[]>();
        void Cell(int row, int column, TextBlock t)
        {
            if (column > 0) t.HorizontalAlignment = HorizontalAlignment.Right;
            t.Margin = new Thickness(0, 4);
            Grid.SetRow(t, row);
            Grid.SetColumn(t, column);
            table.Children.Add(t);
        }
        return () =>
        {
            var stats = s.Stats.For(h.Key);
            label.IsVisible = card.IsVisible = stats.Count > 0;
            if (stats.Any(x => !cells.ContainsKey(x.Id)))
            {
                table.Children.Clear();
                table.RowDefinitions.Clear();
                cells.Clear();
                int row = 0;
                void Next() { table.RowDefinitions.Add(new RowDefinition(GridLength.Auto)); row++; }
                string[] heads = ["", L.T("Now", "Kini"), L.T("Lowest", "Terendah"), L.T("Highest", "Tertinggi"), L.T("Average", "Rata-rata")];
                for (int i = 0; i < 5; i++) Cell(0, i, Ui.T(heads[i], 12, Look.P.Muted, true, wrap: false));
                Next();
                foreach (var g in stats.GroupBy(x => x.Kind))
                {
                    Cell(row, 0, Ui.T($"{SensorStats.KindName(g.Key)} ({SensorStats.Unit(g.Key)})", 12.5, Look.P.Accent2, true, wrap: false));
                    Next();
                    foreach (var x in g)
                    {
                        Cell(row, 0, Ui.T(x.Name, 13, wrap: false));
                        cells[x.Id] = [.. Enumerable.Range(1, 4).Select(i => { var t = Ui.T("", 13, i == 1 ? Look.P.Text : Look.P.Muted, i == 1, wrap: false); Cell(row, i, t); return t; })];
                        Next();
                    }
                }
            }
            foreach (var x in stats)
                foreach (var (t, v) in cells[x.Id].Zip([x.Now, x.Min, x.Max, x.Avg])) t.Text = SensorStats.Format(x.Kind, v);
        };
    }

    static Control Right(Control c) { c.HorizontalAlignment = HorizontalAlignment.Right; return c; }

    // ---------------- Storage ----------------

    void Storage(List<Control> parts)
    {
        if (!s.Results.TryGetValue("Storage", out var r)) { parts.Add(Ui.T("…")); return; }
        if (!s.NeedsAdmin) foreach (var n in r.Notices) parts.Add(Ui.Card(Ui.T(n, 13, Look.P.Muted)));
        parts.Add(Ui.Fill(new CardGrid(300), StorageCheck.Last.Select(d =>
        {
            var gauge = new Gauge { Width = 92, Height = 92, Color = Ui.Color(d.Health is { } x ? DriveHealth.LevelOf(x) : Level.Unknown) };
            gauge.Show(d.Health is { } h ? $"{h}%" : "–", (d.Health ?? 0) / 100.0);
            var facts = new List<string> { d.Kind };
            if (d.Temperature is { } t) facts.Add($"{t} °C");
            var text = Ui.Stack(5, Ui.T(d.Model, 15, bold: true), Ui.T(string.Join(" · ", facts), 12.5, Look.P.Muted), Ui.Pill(d.Health is null && d.Level == Level.Ok ? Level.Unknown : d.Level));
            text.VerticalAlignment = VerticalAlignment.Center;
            return TileButton(Ui.Line(gauge, text, null, 16), d.Model, $"drive:{d.Number}", Look.P.Card, Look.P.CardBorder);
        })));
        // The drives have their own pages; what is left is the free space
        foreach (var sec in r.Sections.Skip(StorageCheck.Last.Count)) parts.Add(SectionCard(sec));
    }

    void DrivePage(List<Control> parts, DriveReport d)
    {
        if (s.Results.GetValueOrDefault("Storage")?.Sections.ElementAtOrDefault(d.Number) is { } sec) parts.Add(SectionCard(sec));
        if (d.Trend is { } t && (t.WrittenPerDayGB ?? 0) > 0) parts.Add(Ui.Card(Ui.T(L.T($"About {t.WrittenPerDayGB:0.#} GB written per day over the last {t.Days:0} days.", $"Sekitar {t.WrittenPerDayGB:0.#} GB ditulis per hari selama {t.Days:0} hari terakhir."))));
        if (d.Smart.Count == 0) { AddAdmin(parts); return; }
        parts.Add(Ui.Label(L.T("Everything the drive reports (SMART)", "Semua yang dilaporkan drive (SMART)")));
        bool ata = d.Smart.Any(x => x.Current is not null);
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(ata ? "34,*,48,62,48,112" : "*,140") };
        void Add(int row, int column, string text, bool head, Level? level)
        {
            var c = Ui.T(text, head ? 12 : 13, head ? Look.P.Muted : level is { } l ? Ui.Color(l) : Look.P.Text, head, new Thickness(0, 4), wrap: false);
            if (column > (ata ? 1 : 0)) c.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetRow(c, row);
            Grid.SetColumn(c, column);
            g.Children.Add(c);
        }
        string[] heads = ata ? ["ID", L.T("Attribute", "Atribut"), L.T("Now", "Kini"), L.T("Worst", "Terburuk"), L.T("Limit", "Batas"), L.T("Raw", "Mentah")] : [L.T("Attribute", "Atribut"), L.T("Value", "Nilai")];
        for (int row = 0; row <= d.Smart.Count; row++)
        {
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var x = row == 0 ? null : d.Smart[row - 1];
            string[] cells = x is null ? heads : ata ? [x.Id, x.Name, $"{x.Current}", $"{x.Worst}", $"{x.Threshold}", $"{x.Raw:N0}"] : [x.Name, $"{x.Raw:N0}"];
            for (int i = 0; i < cells.Length; i++) Add(row, i, cells[i], x is null, x?.Level);
        }
        parts.Add(Ui.Card(g));
    }

    // ---------------- Logs ----------------

    static Border SectionCard(Section sec)
    {
        var head = Ui.Line(null, Ui.T(sec.Title, 14.5, bold: true), sec.Level is { } l ? Ui.Pill(l) : null);
        return Ui.Card(Ui.Stack(8, head, Ui.Rows(sec.Rows)));
    }

    Border Check(string name)
    {
        string title = Scanner.Title(name);
        if (!s.Results.TryGetValue(name, out var r)) return Ui.Card(Ui.T($"{title} …", 15, Look.P.Muted, true));
        var details = Ui.Stack(12);
        foreach (var n in r.Notices) details.Children.Add(Ui.T(n, 13, Look.P.Muted));
        foreach (var sec in r.Sections) details.Children.Add(Ui.Stack(4, Ui.Line(sec.Level is { } l ? Ui.Icon(l, 16) : null, Ui.T(sec.Title, 13.5, Look.P.Accent2, true), null, 8), Ui.Rows(sec.Rows)));
        details.Margin = new Thickness(12, 4, 12, 12);
        // Problems are open from the start, everything else on a click
        details.IsVisible = r.Level is Level.Warn or Level.Bad;
        var arrow = Ui.T(details.IsVisible ? "–" : "+", 18, Look.P.Faint);
        var head = new Tap(Ui.Line(Ui.Icon(r.Level, 24), Ui.Stack(2, Ui.T(title, 15, bold: true), Ui.T(r.Verdict, 12.5, Look.P.Muted)), arrow), title, () =>
        {
            details.IsVisible = !details.IsVisible;
            arrow.Text = details.IsVisible ? "–" : "+";
        }, corner: 18, padding: new Thickness(12, 10)) { IsEnabled = details.Children.Count > 0 };
        if (details.Children.Count == 0) arrow.Text = "";
        return Ui.Card(Ui.Stack(2, head, details), padding: new Thickness(6));
    }
}
