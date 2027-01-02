using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using PCHealth.Core;

namespace Nyanitor.Linux;

sealed class MainWindow : Window
{
    readonly State _s;
    readonly CancellationTokenSource _closed = new();
    readonly Stack<string> _back = new();
    string _page = "Overview";
    Action? _refresh;

    // Parts that stay while the page changes; made again when the theme or language changes
    StackPanel _nav = new(), _host = new();
    ScrollViewer _scroll = new();
    TextBlock _title = new(), _barTitle = new(), _barText = new();
    Border _barNya = new();
    Control _backButton = new Panel();
    Tap? _scan;

    public MainWindow(State? state = null)
    {
        _s = state ?? new State();
        (Title, Width, Height, MinWidth, MinHeight) = (AppInfo.Name, 1180, 850, 620, 480);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        using (var icon = typeof(MainWindow).Assembly.GetManifestResourceStream("nyanitor.png")!) Icon = new WindowIcon(new Bitmap(icon));
        Draw();
        Activated += (_, _) => Motion.Awake = true;
        Deactivated += (_, _) => Motion.Awake = false;
        Closed += (_, _) => _closed.Cancel();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F5) _ = ScanAsync();
            else if (e.Key == Key.Escape || e.Key == Key.Left && e.KeyModifiers == KeyModifiers.Alt) Back();
            else return;
            e.Handled = true;
        };
    }

    public void Start()
    {
        _ = LiveAsync();
        _ = ScanAsync();
    }

    /// <summary>Asks GitHub for a newer version, unless that is turned off in Settings. It only tells.</summary>
    public async Task CheckUpdateAsync()
    {
        if (!Prefs.Current.CheckUpdates || await Task.Run(LinuxUpdate.AskAsync) is not { } newer) return;
        _s.Update = newer;
        if (_page == "Overview") Redraw();
    }

    // ---------------- Work in the background ----------------

    async Task LiveAsync()
    {
        var reader = new LiveReader();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do
            {
                var now = await Task.Run(() => reader.Read(DateTime.Now));
                L.Apply();
                _s.Live.Add(now);
                if (_s.Live.Count > 60) _s.Live.RemoveAt(0);
                _s.Stats.Add(now.Readings);
                if (WindowState != WindowState.Minimized) _refresh?.Invoke();
            } while (await timer.WaitForNextTickAsync(_closed.Token));
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Error("Live numbers", e); }
    }

    bool _busy;

    async Task ScanAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            _s.Results.Clear();
            (_s.Summary, _s.Scanning) = (null, Scanner.Names[0]);
            ShowBar();
            if (_page == "Overview") Redraw();
            _s.Hardware = await Task.Run(LinuxHardware.Read);
            var admin = _s.Admin;
            var results = await Task.Run(() => Scanner.RunAll(admin, n => Dispatcher.UIThread.Post(() => { if (_s.Scanning is not null) { _s.Scanning = n; ShowBar(); } })).ToList());
            foreach (var r in results) _s.Results[r.Name] = r;
            _s.Scanning = null;
            _s.ScanTime = DateTime.Now;
            L.Apply();
            _s.Summary = Summary.Build(_s.Results.Values);
            Log.Info("Scan: " + string.Join(", ", _s.Results.Values.Select(r => $"{r.Name} {r.Level}")) + $" · {_s.Hardware.Count} hardware parts");
        }
        catch (Exception e) { Log.Error("Scan", e); _s.Scanning = null; }
        finally { _busy = false; }
        ShowBar();
        Redraw();
    }

    async void AskAdmin()
    {
        if (_busy || _s.Asking) return;
        (_s.Asking, _s.AdminNote) = (true, null);
        Redraw();
        var (answer, data) = await Task.Run(() => Admin.Ask(Scanner.Days, Drives.Names()));
        L.Apply();
        _s.Asking = false;
        Log.Info($"Admin data: {answer}");
        if (data is not null)
        {
            _s.Admin = data;
            await ScanAsync();
            return;
        }
        _s.AdminNote = answer switch
        {
            Admin.Answer.Refused => L.T("No password given, so nothing was read. You can try again any time.", "Kata sandi tidak diberikan, jadi tidak ada yang dibaca. Bisa dicoba lagi kapan saja."),
            Admin.Answer.NoProgram => L.T("This system has no password window (pkexec), or it took too long.", "Sistem ini tidak punya jendela kata sandi (pkexec), atau terlalu lama."),
            _ => L.T("Reading didn't work. The log has the details.", "Gagal membaca. Detailnya ada di log."),
        };
        Redraw();
    }

    // ---------------- Drawing ----------------

    static readonly (string Page, string Icon)[] Menu = [("Overview", "home"), ("Hardware", "cpu"), ("Storage", "disk"), ("Logs", "logs")];

    static string MenuName(string page) => page switch
    {
        "Overview" => L.T(page, "Ringkasan"), "Storage" => L.T(page, "Penyimpanan"), "Logs" => L.T(page, "Log"), "Settings" => L.T(page, "Pengaturan"), _ => page,
    };

    public void Draw()
    {
        L.Apply();
        Background = Look.P.Bg;
        Foreground = Look.P.Text;
        _nav = new StackPanel { Spacing = 4 };
        _host = new StackPanel { Spacing = 14, Margin = new Thickness(24, 2, 22, 96) };
        _scroll = new ScrollViewer { Content = _host, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        _title = Ui.T("", 22, bold: true, wrap: false);
        _backButton = new Tap(PartIcon.Create("back", 20, Look.P.Text), L.T("Back", "Kembali"), Back, Look.P.Card, Look.P.GhostHover, 18, new Thickness(8)) { Margin = new Thickness(0, 0, 12, 0) };

        var brand = _small ? Ui.Across(0, Ui.Nya(Mood.Happy, 32)) : Ui.Across(10, Ui.Nya(Mood.Happy, 32), Ui.Stack(0, Ui.T(AppInfo.Name, 17, bold: true, wrap: false), Ui.T(L.T("for Linux", "untuk Linux"), 11.5, Look.P.Muted, wrap: false)));
        brand.Margin = new Thickness(6, 2, 0, 16);
        var bottom = new StackPanel { Children = { NavItem("Settings", "settings") } };
        DockPanel.SetDock(brand, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        var side = new Border
        {
            Width = _small ? 67 : 212, Margin = new Thickness(12, 12, 0, 12), CornerRadius = new CornerRadius(26), Background = Look.P.SideBg, BorderBrush = Look.P.CardBorder, BorderThickness = new Thickness(1),
            Child = new DockPanel { Margin = new Thickness(10, 12), Children = { brand, bottom, _nav } },
        };
        foreach (var (page, icon) in Menu) _nav.Children.Add(NavItem(page, icon));
        _navItems = [.. _nav.Children.Concat(bottom.Children).OfType<Tap>()];

        var top = new DockPanel { Height = 40, Margin = new Thickness(24, 12, 24, 10), Children = { _backButton, _title } };
        DockPanel.SetDock(_backButton, Dock.Left);
        DockPanel.SetDock(top, Dock.Top);
        var right = new Panel { Children = { new DockPanel { Children = { top, _scroll } }, Bar() } };
        DockPanel.SetDock(side, Dock.Left);
        Content = new DockPanel { Children = { side, right } };
        ShowBar();
        Show(_page, enter: false);
    }

    Tap[] _navItems = [];
    const double Narrow = 900;
    bool _small;

    /// <summary>In a narrow window the menu shows only its icons.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_navItems.Length == 0 || e.NewSize.Width < Narrow == _small) return;
        _small = !_small;
        Draw();
    }

    Tap NavItem(string page, string icon) =>
        new(_small ? Ui.Across(0, PartIcon.Create(icon, 20, Look.P.Accent)) : Ui.Across(12, PartIcon.Create(icon, 20, Look.P.Accent), Ui.T(MenuName(page), 14, wrap: false)), MenuName(page), () => Open(page), corner: 19, padding: new Thickness(13, 10)) { Tag = page, [ToolTip.TipProperty] = _small ? MenuName(page) : null };

    Border Bar()
    {
        _barTitle = Ui.T("", 14, bold: true, wrap: false);
        _barText = Ui.T("", 12, Look.P.Muted, wrap: false);
        _barNya = new Border { Width = 36, Height = 36 };
        _scan = Ui.Primary(L.T("Scan", "Pindai"), () => _ = ScanAsync());
        var text = Ui.Stack(1, _barTitle, _barText);
        (text.Width, text.VerticalAlignment) = (226, VerticalAlignment.Center);
        return new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 12, 14), CornerRadius = new CornerRadius(28), Padding = new Thickness(14, 8, 9, 8),
            Background = Look.P.BarBg, BorderBrush = Look.P.CardBorder, BorderThickness = new Thickness(1), BoxShadow = BoxShadows.Parse("0 4 24 0 #70000000"),
            Child = Ui.Across(12, _barNya, text, _scan),
        };
    }

    void ShowBar()
    {
        bool scanning = _s.Scanning is not null;
        int done = Math.Max(0, Array.IndexOf(Scanner.Names, _s.Scanning));
        _barNya.Child = Ui.Nya(Nya.MoodFor(_s.Summary?.Level, scanning), 32);
        _barTitle.Text = _s.Summary?.Title ?? L.T($"Scanning {Scanner.Title(_s.Scanning)}…", $"Memindai {Scanner.Title(_s.Scanning)}…");
        _barText.Text = scanning ? L.T($"{done + 1} of {Scanner.Names.Length}", $"{done + 1} dari {Scanner.Names.Length}")
            : _s.ScanTime is { } t ? L.T($"Last scan {t:HH:mm}", $"Terakhir dipindai {t:HH:mm}") : "";
        if (_scan is not null) _scan.IsEnabled = !scanning;
        if (_scan is not null) _scan.Opacity = scanning ? 0.5 : 1;
    }

    public void Open(string page)
    {
        if (page == _page) return;
        // The pages of the menu are where "back" ends
        if (_navItems.Any(n => (string?)n.Tag == page)) _back.Clear(); else _back.Push(_page);
        Show(page, enter: true);
    }

    void Back()
    {
        if (_back.Count > 0) Show(_back.Pop(), enter: true);
    }

    /// <summary>Same page with new data: no movement, and the place on the page stays.</summary>
    void Redraw()
    {
        var at = _scroll.Offset;
        Show(_page, enter: false);
        Dispatcher.UIThread.Post(() => _scroll.Offset = at, DispatcherPriority.Loaded);
    }

    void Show(string page, bool enter)
    {
        L.Apply();
        var (title, parts, refresh) = page == "Settings" ? (MenuName(page), Settings(), (Action?)null) : new Pages(_s, Open, AskAdmin).Build(page);
        (_page, _refresh, _title.Text) = (page, refresh, title);
        _backButton.IsVisible = _back.Count > 0;
        string root = _back.Count > 0 ? _back.Last() : page;
        foreach (var n in _navItems)
        {
            bool here = (string?)n.Tag == root;
            n.Background = here ? Look.P.NavSelected : Brushes.Transparent;
        }
        _host.Children.Clear();
        _host.Children.AddRange(parts);
        refresh?.Invoke();
        if (!enter) return;
        _scroll.Offset = default;
        Motion.Enter(parts.SelectMany(p => p is TileGrid or CardGrid ? ((Panel)p).Children : (IEnumerable<Control>)[p]));
    }

    // ---------------- Settings ----------------

    List<Control> Settings()
    {
        Tap Choice(string name, Control body, bool on, Action pick) => new(body, name, pick, on ? Look.P.NavSelected : Look.P.BarBg, on ? Look.P.NavSelected : Look.P.GhostHover, 16, new Thickness(14, 10))
            { BorderBrush = on ? Look.P.Accent : Look.P.CardBorder, BorderThickness = new Thickness(on ? 2 : 1), Margin = new Thickness(0, 0, 10, 10) };

        var themes = new WrapPanel();
        foreach (var name in Prefs.Themes)
        {
            var p = Look.Get(name);
            var dots = Ui.Across(4, [.. new[] { p.Bg, p.Accent, p.Accent2 }.Select(c => new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = c, BorderBrush = Look.P.CardBorder, BorderThickness = new Thickness(1) })]);
            themes.Children.Add(Choice(name, Ui.Across(10, dots, Ui.T(name, wrap: false)), name == Look.Name, () =>
            {
                Prefs.Update(d => d with { Theme = name });
                Look.Apply(name);
                Application.Current!.RequestedThemeVariant = Look.P.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
                Draw();
            }));
        }
        var languages = new WrapPanel();
        foreach (var (code, name) in L.Languages)
            languages.Children.Add(Choice(name, Ui.T(name, wrap: false), code == L.Code, () =>
            {
                L.Use(code);
                L.Save();
                Draw();
                _ = ScanAsync(); // the results were written in the other language
            }));

        var checks = new WrapPanel();
        foreach (var (on, name) in new[] { (true, L.T("When Nyanitor opens", "Saat Nyanitor dibuka")), (false, L.T("Never", "Jangan")) })
            checks.Children.Add(Choice(name, Ui.T(name, wrap: false), on == Prefs.Current.CheckUpdates, () =>
            {
                Prefs.Update(d => d with { CheckUpdates = on });
                Redraw();
            }));

        var note = Ui.T("", 12.5, Look.P.Muted);
        var buttons = new WrapPanel { Children =
        {
            Spaced(Ui.Primary(L.T("Save report", "Simpan laporan"), () => SaveReport(note))),
            Spaced(Ui.Ghost(L.T("Copy hardware list", "Salin daftar hardware"), () => CopyHardware(note))),
            Spaced(Ui.Ghost(L.T("Open log folder", "Buka folder log"), () => { if (Sys.Run("xdg-open", [Log.Dir], 5000) is not { Exit: 0 }) note.Text = Log.Dir; })),
        } };
        static Control Spaced(Control c) { c.Margin = new Thickness(0, 0, 10, 10); return c; }

        string licenses = new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream("licenses.txt")!).ReadToEnd();
        var licenseText = new ScrollViewer { MaxHeight = 320, IsVisible = false, Content = Ui.T(licenses, 12, Look.P.Muted) };
        var licenseButton = Ui.Ghost(L.T("Licenses", "Lisensi"), () => licenseText.IsVisible = !licenseText.IsVisible);
        (licenseButton.HorizontalAlignment, licenseButton.Margin) = (HorizontalAlignment.Left, new Thickness(0, 6, 0, 0));
        return
        [
            Ui.Card(Ui.Stack(10, Ui.T(L.T("Theme", "Tema"), 15, bold: true), themes)),
            Ui.Card(Ui.Stack(10, Ui.T(L.T("Language", "Bahasa"), 15, bold: true), languages)),
            Ui.Card(Ui.Stack(10, Ui.T(L.T("Check for a new version", "Cek versi baru"), 15, bold: true),
                Ui.T(L.T("Asks github.com which version is the newest. It sends nothing about you or your PC, and installs nothing.", "Bertanya ke github.com versi mana yang terbaru. Tidak mengirim data tentang kamu atau PC-mu, dan tidak memasang apa pun."), 13, Look.P.Muted), checks)),
            Ui.Card(Ui.Stack(10, Ui.T(L.T("Report", "Laporan"), 15, bold: true),
                Ui.T(L.T("One file to send to someone who helps you. It has no serial numbers, MAC addresses, user name or PC name.", "Satu file untuk dikirim ke orang yang membantumu. Tanpa nomor seri, alamat MAC, nama user, atau nama PC."), 13, Look.P.Muted), buttons, note)),
            Ui.Card(Ui.Stack(6, Ui.T($"{AppInfo.Name} {AppInfo.Version} {L.T("for Linux", "untuk Linux")}", 15, bold: true), Ui.T(AppInfo.Author, 13, Look.P.Muted),
                Ui.T(L.T("An early version: it only reads and never changes your system. Its only internet connection is the check for a new version.", "Versi awal: hanya membaca dan tidak pernah mengubah sistemmu. Satu-satunya koneksi internetnya adalah cek versi baru."), 13, Look.P.Muted),
                licenseButton, licenseText)),
        ];
    }

    async void SaveReport(TextBlock note)
    {
        try
        {
            string html = Report.Html(_s.Summary, _s.Results.Values, _s.Hardware, new(StorageCheck.Last, null, null, null), DateTime.Now, Environment.UserName, Environment.MachineName);
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = $"nyanitor-report-{DateTime.Now:yyyy-MM-dd}.html", DefaultExtension = "html",
                FileTypeChoices = [new FilePickerFileType("HTML") { Patterns = ["*.html"] }],
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(html);
            note.Text = L.T($"Saved: {file.Name}", $"Tersimpan: {file.Name}");
        }
        catch (Exception e)
        {
            Log.Error("Save report", e);
            note.Text = L.T($"Could not save: {e.Message}", $"Gagal menyimpan: {e.Message}");
        }
    }

    async void CopyHardware(TextBlock note)
    {
        try
        {
            if (Clipboard is null) return;
            await Clipboard.SetTextAsync(string.Join("\n", _s.Hardware.Select(h => $"{h.Title}: {h.Headline}" + string.Concat(h.Specs.Select(r => r.Sub ? $"\n    {r.Value}" : $"\n  {r.Label}: {r.Value}")))));
            note.Text = L.T("Copied.", "Tersalin.");
        }
        catch (Exception e) { Log.Error("Copy", e); }
    }
}
