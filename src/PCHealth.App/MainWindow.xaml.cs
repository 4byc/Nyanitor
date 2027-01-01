using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>
/// Floating sidebar, one page on the right, and a floating bar with the scan below it. Pages: Overview (status first), Hardware (tabs: Parts, Live charts),
/// Checks, one page per check, chart detail ("chart:Key"), hardware detail ("hw:key"), Advice, Settings.
/// </summary>
public partial class MainWindow : Window
{
    const string Overview = "Overview", Live = "Live", Advice = "Advice", SettingsPage = "Settings", ChartPrefix = "chart:",
                 HardwarePageKey = "Hardware", ChecksPageKey = "Checks", HwPrefix = "hw:", StoragePage = "hw:storage";
    // Temperature and Storage live with the hardware (CPU page, Storage node); the Logs section keeps the rest
    internal static readonly string[] LogChecks = ["Event Log", "BSOD", "Drivers"];
    static readonly TimeSpan Keep = TimeSpan.FromMinutes(30);

    readonly List<LiveSample> _samples = [];
    readonly List<ChartTile> _charts = [];
    readonly Dictionary<string, CheckResult> _results = [];
    ScanOptions _options;
    TimeSpan _range = TimeSpan.FromMinutes(1);
    bool _scanning, _closed, _compact;
    int _monitorCols = 2;
    string? _scanningCheck, _scanTime, _sensorError;
    string _page = Overview;
    ChartDetail? _chartDetail;
    List<HwComponent>? _hardware;
    Task? _hardwareLoad;
    readonly SensorStats _stats = new();
    Action? _liveRefresh;
    int _gridCols = 3;
    // The grid on Hardware (boxes / live charts) is sized to the visible area so it fits without scrolling;
    // below _fitMin per row it stops shrinking and the page scrolls instead.
    FrameworkElement? _fit;
    double _fitMin;
    // Scan button: Nya's paw + text, made once so the kneading animation isn't restarted by every Render
    readonly System.Windows.Shapes.Path _paw = Paw.Create(15);
    readonly TextBlock _scanText = new() { VerticalAlignment = VerticalAlignment.Center };
    bool _pawKneading;
    UpdateCheck.Release? _update;

    public MainWindow(ScanOptions options, bool autoScan)
    {
        _options = options;
        InitializeComponent();
        PageView.SizeChanged += (_, _) => ApplyFit();
        Side.SizeChanged += (_, _) => MovePill(animate: false);
        NavScroll.ScrollChanged += (_, _) => MovePill(animate: false);
        StateChanged += (_, _) => FitFrame();
        // Nothing moves by itself while nobody is looking
        IsVisibleChanged += (_, _) => Motion.Awake(IsVisible && IsActive);
        Activated += (_, _) => Motion.Awake(IsVisible);
        Deactivated += (_, _) => Motion.Awake(false);
        _paw.Margin = new Thickness(0, 0, 8, 0);
        var scanContent = new StackPanel { Orientation = Orientation.Horizontal };
        scanContent.Children.Add(_paw);
        scanContent.Children.Add(_scanText);
        ScanButton.Content = scanContent;
        Render();

        KeyDown += (_, e) => { if (e.Key == Key.Escape && _page != Overview) Back_Click(this, e); };
        Closed += (_, _) => { _closed = true; StopTools(); };
        if (autoScan) Loaded += async (_, _) =>
        {
            Greet();
            _ = MonitorLoopAsync(int.MaxValue);
            _ = CheckUpdateAsync();
            await ScanAsync();
        };
    }

    /// <summary>Scan results hold finished text, so switching language = rebuild the page and scan again.</summary>
    public async Task SetLanguageAsync(string code, bool save = true)
    {
        if (_scanning || code == L.Code) return;
        L.Use(code);
        if (save) L.Save();
        Render();
        await ScanAsync();
    }

    /// <summary>Switch theme: colors come from Theme.P, the same page is rebuilt.</summary>
    public void SetTheme(string name, bool save = true)
    {
        // The old look gives way through a wavy hole
        var before = Motion.On && IsVisible ? Picture() : null;
        Theme.Apply(name);
        if (save) Prefs.Update(p => p with { Theme = Theme.Name });
        Render();
        if (before is null) return;
        Reveal reveal = null!;
        Cover.Content = reveal = new Reveal(before, Mouse.GetPosition(Root), () => { if (Cover.Content == reveal) Cover.Content = null; });
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Theme.Frame(this);
    }

    void Root_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool compact = e.NewSize.Width < 760;
        int cols = e.NewSize.Width < 700 ? 1 : e.NewSize.Width < 1000 ? 2 : 4;      // live charts
        int grid = e.NewSize.Width < 700 ? 1 : e.NewSize.Width < 1000 ? 2 : e.NewSize.Width < 1500 ? 3 : 4; // part boxes
        if (compact == _compact && cols == _monitorCols && grid == _gridCols) return;
        _compact = compact;
        _monitorCols = cols;
        _gridCols = grid;
        SideCol.Width = new GridLength(compact ? 76 : 224);
        Render();
    }

    void Back_Click(object sender, RoutedEventArgs e) =>
        Open(_page.StartsWith(ChartPrefix) ? Live : _page.StartsWith(HwPrefix) ? HardwarePageKey : IsCheckPage ? ChecksPageKey : IsToolPage ? ToolsPage : Overview);

    bool IsCheckPage => Scanner.Checks.Any(c => c.Name == _page);

    /// <summary>Hardware specs are read in the background (WMI can be slow), at start and on every scan.</summary>
    Task LoadHardwareAsync() => _hardwareLoad = Task.Run(() =>
    {
        // Background thread: use the app language's date/number format, not Windows' (else "01 Des 2025" in English)
        L.Apply();
        return HardwareInfo.Read();
    }).ContinueWith(t =>
    {
        if (t.Exception is { } e) Log.Error("Hardware specs", e.InnerException ?? e);
        _hardware = t.IsCompletedSuccessfully ? t.Result : [];
        RenderSoon();
    }, TaskScheduler.FromCurrentSynchronizationContext());

    async Task CheckUpdateAsync()
    {
        if (!_options.Online || !Prefs.Current.CheckUpdates) return;
        var r = await UpdateCheck.CheckAsync();
        if (r is not null && UpdateCheck.IsNewer(AppInfo.Version, r.Version)) { _update = r; RenderSoon(); }
    }

    /// <summary>Read the sensors every second, off the UI thread.</summary>
    public async Task MonitorLoopAsync(int count)
    {
        for (int i = 0; i < count && !_closed; i++)
        {
            var sw = Stopwatch.StartNew();
            string? error = null;
            try
            {
                var s = await Task.Run(LiveMonitor.Sample);
                _samples.Add(s);
                _samples.RemoveAll(x => x.Time < s.Time - Keep);
                if (s.Readings is { } readings) _stats.Add(readings);
                RefreshCharts();
                _liveRefresh?.Invoke();
            }
            catch (Exception e) { error = e.Message; }
            if (error != _sensorError)
            {
                if (error is not null) Log.Warn($"Sensors: {error}");
                _sensorError = error;
                RenderSoon();
            }
            await Task.Delay(Math.Max(100, 1000 - (int)sw.ElapsedMilliseconds));
        }
    }

    /// <summary>Size this grid to the space left on screen (see _fit).</summary>
    void Fit(FrameworkElement grid, double min)
    {
        _fit = grid;
        _fitMin = min;
        ApplyFit();
        Dispatcher.BeginInvoke(ApplyFit, System.Windows.Threading.DispatcherPriority.Loaded); // once the tabs have a height
    }

    void ApplyFit()
    {
        if (_fit is null || PageView.ActualHeight <= 0) return;
        double used = PageHost.Margin.Top + PageHost.Margin.Bottom;
        foreach (FrameworkElement e in PageHost.Children)
            if (e != _fit) used += (e.ActualHeight > 0 ? e.ActualHeight : 36) + e.Margin.Top + e.Margin.Bottom;
        double h = Math.Max(_fitMin, Math.Floor(PageView.ActualHeight - used - 1));
        if (Math.Abs(_fit.Height - h) > 0.5 || double.IsNaN(_fit.Height)) _fit.Height = h;
    }

    /// <summary>A check shown inside a hardware page (Temperature on the CPU page, SMART on Storage).</summary>
    UIElement HealthCard(string check, string title)
    {
        var sp = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        if (_results.TryGetValue(check, out var r) && !_scanning)
        {
            var pill = Ui.Pill(r.Level);
            DockPanel.SetDock(pill, Dock.Right);
            head.Children.Add(pill);
        }
        head.Children.Add(Ui.T(title, 13.5, Ui.Accent2, FontWeights.SemiBold, wrap: false));
        sp.Children.Add(head);
        if (r is not null && !_scanning) sp.Children.Add(Details(r));
        else sp.Children.Add(Ui.T(_scanningCheck == check ? L.T("Scanning…", "Memindai…") : L.T("Waiting for the scan…", "Menunggu scan…"), 13, Ui.Muted));
        return Ui.Card(sp);
    }

    void RefreshCharts()
    {
        foreach (var c in _charts) c.Refresh(_range);
        _chartDetail?.Refresh(_range);
    }

    // ---------------- Scan ----------------

    public async Task ScanAsync()
    {
        if (_scanning) return;
        _scanning = true;
        ScanButton.IsEnabled = false;
        _results.Clear();
        var hardware = LoadHardwareAsync();

        foreach (var (name, check) in Scanner.Checks)
        {
            _scanningCheck = name;
            RenderSoon();
            var options = _options;
            _results[name] = await Task.Run(() => Scanner.Run(name, check, options));
        }

        await hardware;
        Log.Info("Scan: " + string.Join(", ", _results.Values.Select(r => $"{r.Name} {r.Level}")) + $" · {_hardware?.Count ?? 0} hardware parts");
        _scanningCheck = null;
        _scanning = false;
        L.Apply();
        _scanTime = DateTime.Now.ToString("HH:mm");
        ScanButton.IsEnabled = true;
        RenderSoon();
        foreach (var nya in new[] { BarNya.Content, _heroNya }.OfType<UIElement>()) Motion.Hop(nya);
    }

    async void ScanButton_Click(object sender, RoutedEventArgs e) => await ScanAsync();

    // ---------------- Layout ----------------

    void Open(string page)
    {
        // A check that belongs to a part opens that part's page
        string before = _page;
        _page = page switch { "Temperature" => HwPrefix + "cpu", "Storage" => StoragePage, _ => page };
        PageView.ScrollToTop();
        _enter = _page != before;
        Render();
        _enter = false;
    }

    void Render()
    {
        L.Apply();
        var summary = !_scanning && _results.Count > 0 ? Summary.Build(_results.Values) : null;
        _scanText.Text = _scanning ? L.T("Scanning…", "Memindai…") : L.T("Scan again", "Scan ulang");
        _paw.Fill = Theme.P.OnAccent;
        System.Windows.Automation.AutomationProperties.SetName(ScanButton, _scanText.Text);
        if (_scanning && !_pawKneading) Paw.Knead(_paw);
        else if (!_scanning && _pawKneading) Paw.Stop(_paw, done: true);
        _pawKneading = _scanning;
        // A page comes in when it is opened; the first one when the intro makes way for it
        int untilReveal = (int)(_revealAt - DateTime.Now).TotalMilliseconds;
        _enterDelay = _enter ? 0 : untilReveal > 0 ? untilReveal : null;
        SetWindowButtons();
        RenderNotices();
        RenderSidebar();
        RenderPage(summary);
        RenderBar(summary);
        RefreshCharts();
        if (_enterDelay is not int wait || !Motion.On) return;
        Motion.EnterParts(PageHost, 0, 46, wait);
        _quietUntil = DateTime.Now.AddMilliseconds(wait + 950);
    }

    // ---------------- Window, bar, movement ----------------

    const double LogoSize = 30;
    bool _enter;
    int? _enterDelay;
    DateTime _revealAt;
    UIElement? _heroNya;
    Button? _sizeButton;
    (string, string) _frameFor;

    DateTime _quietUntil;
    DispatcherTimer? _later;

    /// <summary>Render for work in the background: waits while a page is still coming in, so its movement is not cut off.</summary>
    void RenderSoon()
    {
        var wait = _quietUntil - DateTime.Now;
        if (wait <= TimeSpan.Zero || DateTime.Now < _revealAt) { Render(); return; }
        if (_later is not null) return;
        _later = new DispatcherTimer { Interval = wait };
        _later.Tick += (_, _) => { _later?.Stop(); _later = null; Render(); };
        _later.Start();
    }

    /// <summary>The intro, once.</summary>
    void Greet()
    {
        if (!Motion.On) return;
        _revealAt = DateTime.Now.AddMilliseconds(Intro.RevealMs);
        var logo = ((Panel)((Button)Brand.Children[0]).Content).Children[0];
        Cover.Content = new Intro(logo.TranslatePoint(new Point(LogoSize / 2, LogoSize / 2), Root), LogoSize, () => Cover.Content = null);
        Motion.Enter(Bar, 0, 90, Intro.RevealMs + 250);
    }

    /// <summary>How the window looks now.</summary>
    RenderTargetBitmap Picture()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
            dc.DrawRectangle(new VisualBrush(Root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(Root.RenderSize) }, null, new Rect(Root.RenderSize));
        var image = new RenderTargetBitmap((int)Math.Ceiling(Root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(Root.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        image.Render(drawing);
        image.Freeze();
        return image;
    }

    /// <summary>Theme, minimize, maximize, close. Made again only after another language or theme.</summary>
    void SetWindowButtons()
    {
        if (_frameFor == (L.Code, Theme.Name)) return;
        _frameFor = (L.Code, Theme.Name);
        BarHome.Content = Ui.IconButton("\uE80F", L.T("Overview", "Ringkasan"), () => Open(Overview));
        _sizeButton = Ui.IconButton("", "", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        WindowButtons.Children.Clear();
        WindowButtons.Children.Add(Ui.IconButton("\uE790", L.T("Change theme", "Ganti tema"), () => SetTheme(Theme.Next)));
        WindowButtons.Children.Add(Ui.IconButton("\uE921", L.T("Minimize", "Kecilkan"), () => WindowState = WindowState.Minimized));
        WindowButtons.Children.Add(_sizeButton);
        WindowButtons.Children.Add(Ui.IconButton("\uE8BB", L.T("Close", "Tutup"), Close));
        foreach (Button b in WindowButtons.Children)
        {
            ((TextBlock)b.Content).FontSize = b == WindowButtons.Children[0] ? 15 : 11;
            b.Focusable = false;
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        }
        FitFrame();
    }

    void FitFrame()
    {
        bool full = WindowState == WindowState.Maximized;
        // Windows places a maximized window a little outside the screen on every side
        Root.Margin = full ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + 4) : default;
        if (_sizeButton is null) return;
        ((TextBlock)_sizeButton.Content).Text = full ? "\uE923" : "\uE922";
        string name = full ? L.T("Restore size", "Kembalikan ukuran") : L.T("Maximize", "Besarkan");
        _sizeButton.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(_sizeButton, name);
    }

    void RenderBar(Summary? s)
    {
        ((Button)BarHome.Content).IsEnabled = _page != Overview;
        var nya = new Grid { Width = 34, Height = 32 };
        nya.Children.Add(NyaView.Face(Nya.MoodFor(s?.Level, _scanning || s is null), 30));
        if (s is not null)
        {
            var sign = Ui.Icon(s.Level, 14);
            (sign.HorizontalAlignment, sign.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Bottom);
            nya.Children.Add(sign);
        }
        BarNya.Content = nya;
        BarTitle.Text = s?.Title ?? (_scanning ? L.T($"Scanning {Scanner.Title(_scanningCheck)}…", $"Memindai {Scanner.Title(_scanningCheck)}…") : L.T("Not scanned yet", "Belum dipindai"));
        BarTitle.ToolTip = BarTitle.Text;
        BarText.Text = s is not null && _scanTime is not null ? L.T($"Scanned at {_scanTime}", $"Dipindai {_scanTime}") : "";
        BarTrack.Visibility = _scanning ? Visibility.Visible : Visibility.Collapsed;
        double part = (_results.Count + 0.5) / (Scanner.Checks.Count() + 0.5), width = ((FrameworkElement)BarTitle.Parent).Width * (_scanning ? part : 0);
        if (Motion.On && _scanning) BarFill.BeginAnimation(WidthProperty, new System.Windows.Media.Animation.DoubleAnimation(width, TimeSpan.FromMilliseconds(500)));
        else
        {
            BarFill.BeginAnimation(WidthProperty, null);
            BarFill.Width = width;
        }
    }

    // ---------------- Sidebar ----------------

    Button? _navSelected;
    string _navOpen = "";
    double _pillY = double.NaN;

    bool InHardware => _page is HardwarePageKey or Live || _page.StartsWith(HwPrefix) || _page.StartsWith(ChartPrefix);
    bool InLogs => _page == ChecksPageKey || IsCheckPage;
    bool InTools => _page == ToolsPage || IsToolPage;

    /// <summary>The four parts, with the tree of the open one under it.</summary>
    void RenderSidebar()
    {
        _navSelected = null;
        Brand.Children.Clear();
        // Logo: Janitor Nya's always-happy face (not a status icon, so nobody reads it as "healthy")
        var logo = new StackPanel { Orientation = Orientation.Horizontal };
        logo.Children.Add(NyaView.Face(Mood.Happy, LogoSize));
        if (!_compact)
        {
            var name = Ui.T("", 16, weight: FontWeights.SemiBold, margin: new Thickness(10, 0, 0, 0), wrap: false);
            name.Inlines.Add(new System.Windows.Documents.Run("Nya") { Foreground = Ui.Accent });
            name.Inlines.Add(new System.Windows.Documents.Run(AppInfo.Name[3..]));
            name.VerticalAlignment = VerticalAlignment.Center;
            logo.Children.Add(name);
        }
        var brand = Motion.Press(new Button { Content = logo, Style = (Style)FindResource("NavItem"), Padding = new Thickness(_compact ? 0 : 8, 4, _compact ? 0 : 14, 4), HorizontalAlignment = _compact ? HorizontalAlignment.Center : HorizontalAlignment.Left });
        brand.ToolTip = L.T("Overview", "Ringkasan");
        System.Windows.Automation.AutomationProperties.SetName(brand, L.T("Nyanitor, go to Overview", "Nyanitor, ke Ringkasan"));
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(brand, true); // part of it is in the strip that moves the window
        brand.Click += (_, _) => Open(Overview);
        Brand.Children.Add(brand);

        Nav.Children.Clear();
        Nav.Children.Add(NavItem(Overview, Ui.Glyph("\uE80F"), L.T("Overview", "Ringkasan"), _page is Overview or Advice));
        // A closed part shows the worst status inside it as a dot
        bool tree = !_compact;
        Nav.Children.Add(NavItem(HardwarePageKey, WithDot("\uE7F4", tree && InHardware ? null : Worst("Temperature", "Storage")), "Hardware", tree ? _page == HardwarePageKey : InHardware));
        int at = Nav.Children.Count;
        if (tree && InHardware) HardwareTree();
        Nav.Children.Add(NavItem(ChecksPageKey, WithDot("\uE9D5", tree && InLogs ? null : Worst(LogChecks)), L.T("Logs", "Log"), tree ? _page == ChecksPageKey : InLogs));
        if (tree && InLogs)
        {
            at = Nav.Children.Count;
            for (int i = 0; i < LogChecks.Length; i++)
            {
                string name = LogChecks[i];
                Level? lv = _results.TryGetValue(name, out var res) && !_scanning ? res.Level : null;
                var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = lv is Level l ? Ui.Color(l) : Brushes.Transparent, Stroke = lv is null ? Ui.Faint : null, StrokeThickness = 1, VerticalAlignment = VerticalAlignment.Center };
                Nav.Children.Add(TreeItem(name, dot, Scanner.Title(name), _page == name, [], i == LogChecks.Length - 1));
            }
        }
        // Tools: speed test, stress test, memory test (the report is a box on the Tools page). The dot means a test is running
        bool busy = _benchCts is not null || _stress is not null;
        Nav.Children.Add(NavItem(ToolsPage, WithDot("\uE90F", null, busy && !(tree && InTools) ? Ui.Accent : null), L.T("Tools", "Alat"), tree ? _page == ToolsPage : InTools));
        if (tree && InTools)
        {
            at = Nav.Children.Count;
            ToolsTree();
        }

        NavBottom.Children.Clear();
        NavBottom.Children.Add(NavItem(SettingsPage, Ui.Glyph("\uE713"), L.T("Settings", "Pengaturan"), _page == SettingsPage));

        MovePill(animate: true);
        string open = !tree ? "" : InHardware ? "hardware" : InLogs ? "logs" : InTools ? "tools" : "";
        if (open != _navOpen && open != "")
            for (int i = at, wait = 0; i < Nav.Children.Count && Nav.Children[i] is Grid row; i++, wait += 25) Motion.Enter(row, 0, -14, wait);
        _navOpen = open;
    }

    Level? Worst(params string[] checks)
    {
        if (_scanning) return null;
        var levels = checks.Where(_results.ContainsKey).Select(c => _results[c].Level).ToList();
        return levels.Count == 0 ? null : levels.Aggregate(LevelText.Max);
    }

    static Grid WithDot(string glyph, Level? level, Brush? color = null)
    {
        var g = new Grid { Width = 18, Height = 18 };
        g.Children.Add(Ui.Glyph(glyph));
        if (level is Level l && l != Level.Ok) color = Ui.Color(l);
        if (color is not null)
            g.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 8, Height = 8, Fill = color, Stroke = Theme.P.SideBg, StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -2, -1),
            });
        return g;
    }

    /// <summary>Puts the colored pill behind the open page's item.</summary>
    void MovePill(bool animate)
    {
        if (_navSelected is not { } b) return;
        Side.UpdateLayout();
        if (b.ActualHeight == 0) return; // not on screen yet; the sidebar says when it is
        // The place in the layout, without the movement the item may be making
        var at = new Vector();
        for (Visual v = b; v != Side; v = (Visual)VisualTreeHelper.GetParent(v)) at += VisualTreeHelper.GetOffset(v);
        bool inMenu = Nav.IsAncestorOf(b);
        double top = NavScroll.TranslatePoint(default, Side).Y;
        Pill.Visibility = !inMenu || (at.Y + b.ActualHeight > top && at.Y < top + NavScroll.ActualHeight) ? Visibility.Visible : Visibility.Hidden;
        (Pill.Width, Pill.Height, Pill.Margin) = (b.ActualWidth, b.ActualHeight, new Thickness(at.X, 0, 0, 0));
        if (at.Y == _pillY) return;
        Motion.SlideTo(Pill, at.Y, animate && !double.IsNaN(_pillY));
        _pillY = at.Y;
    }

    /// <summary>Hardware in the sidebar, as a tree: Motherboard ▸ CPU, GPU, RAM, drives, network, Windows; then Live charts.</summary>
    void HardwareTree()
    {
        string[] order = ["cpu", "gpu", "memory", "storage", "network", "os"];
        var board = _hardware?.FirstOrDefault(h => h.Kind == "board");
        var drives = (_hardware ?? []).Where(h => h.Kind == "disk").ToArray();
        // Rows under the board: parts, with the drives grouped under one Storage node
        var rows = (_hardware ?? []).Where(h => h.Kind is not ("board" or "disk"))
            .Select(h => (Kind: h.Kind, Page: HwPrefix + h.Key, Title: h.Title))
            .Concat(drives.Length > 0 || _hardware is null ? [("storage", StoragePage, L.T("Storage", "Penyimpanan"))] : [])
            .OrderBy(x => Array.IndexOf(order, x.Kind) is var i && i >= 0 ? i : order.Length).ToList();
        FrameworkElement Icon(string kind, bool sel) => PartIcon.Create(kind, 13, sel ? Ui.Accent : Ui.Muted);
        // Health dot from the check that belongs to the part
        Level? Health(string kind) => kind switch
        {
            "cpu" => Result("Temperature"),
            "storage" => Result("Storage"),
            _ => null,
        };
        Level? Result(string check) => !_scanning && _results.TryGetValue(check, out var r) ? r.Level : null;

        bool[] under = board is null ? [] : [true];
        if (board is not null)
            Nav.Children.Add(TreeItem(HwPrefix + board.Key, Icon("board", _page == HwPrefix + board.Key), board.Title, _page == HwPrefix + board.Key, [], false));
        for (int i = 0; i < rows.Count; i++)
        {
            var (kind, page, title) = rows[i];
            bool last = i == rows.Count - 1;
            Nav.Children.Add(TreeItem(page, Icon(kind, _page == page), title, _page == page, under, last && board is not null, Health(kind)));
            if (kind == "storage")
                for (int d = 0; d < drives.Length; d++)
                {
                    string dp = HwPrefix + drives[d].Key;
                    Nav.Children.Add(TreeItem(dp, Icon("disk", _page == dp), drives[d].Title, _page == dp, [.. under, !last], d == drives.Length - 1));
                }
        }
        bool live = _page == Live || _page.StartsWith(ChartPrefix);
        var chartIcon = Ui.Glyph("\uE9D2", 13, live ? Ui.Accent : Ui.Muted);
        Nav.Children.Add(TreeItem(Live, chartIcon, L.T("Live charts", "Grafik live"), live, [], true));
    }

    /// <summary>A smaller sidebar row inside a tree, with the tree lines drawn on its left.</summary>
    FrameworkElement TreeItem(string page, FrameworkElement icon, string text, bool selected, bool[] guides, bool last, Level? health = null)
    {
        const double step = 18;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        icon.VerticalAlignment = VerticalAlignment.Center;
        var box = new Grid { Width = 16 };
        box.Children.Add(icon);
        sp.Children.Add(box);
        var label = Ui.T(text, 13, selected ? Ui.Accent : Ui.Muted, selected ? FontWeights.SemiBold : FontWeights.Normal, new Thickness(9, 0, 0, 0), wrap: false);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        sp.Children.Add(label);
        if (health is Level h && h != Level.Ok)
            sp.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = Ui.Color(h), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = LevelText.Label(h) });
        var b = new Button
        {
            Style = (Style)FindResource("NavItem"), Content = sp, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        Motion.Press(b);
        if (selected) _navSelected = b;
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.Click += (_, _) => Open(page);

        var row = new Grid { Margin = new Thickness(9, 0, 0, 0) }; // tree hangs under the parent's icon
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((guides.Length + 1) * step) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new HardwarePage.TreeLines(guides, last, step));
        Grid.SetColumn(b, 1);
        row.Children.Add(b);
        return row;
    }

    Button NavItem(string page, FrameworkElement icon, string text, bool selected)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        // Fixed-width icon column so the text lines up; the icon itself isn't stretched
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var box = new Grid { Width = 18 };
        box.Children.Add(icon);
        sp.Children.Add(box);
        if (!_compact)
            sp.Children.Add(Ui.T(text, 13.5, selected ? Ui.Accent : Ui.Text,
                                 selected ? FontWeights.SemiBold : FontWeights.Normal, new Thickness(12, 0, 0, 0), wrap: false));
        var b = new Button
        {
            Style = (Style)FindResource("NavItem"),
            Content = sp,
            HorizontalContentAlignment = _compact ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            ToolTip = _compact ? text : null,
        };
        Motion.Press(b);
        if (selected) _navSelected = b;
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.Click += (_, _) => Open(page);
        return b;
    }

    // ---------------- Pages ----------------

    void RenderPage(Summary? summary)
    {
        PageHost.Children.Clear();
        _fit = null;
        _charts.Clear();
        _chartDetail = null;
        _liveRefresh = null;
        _heroNya = null;
        TitleBadge.Content = null;
        HeaderTools.Content = null;
        string back = _page.StartsWith(ChartPrefix) ? L.T("Live charts", "Grafik live")
            : _page.StartsWith(HwPrefix) ? L.T("Hardware", "Hardware")
            : IsCheckPage ? L.T("Logs", "Log")
            : IsToolPage ? L.T("Tools", "Alat")
            : L.T("Overview", "Ringkasan");
        BackButton.ToolTip = back = L.T("Back to ", "Kembali ke ") + back;
        System.Windows.Automation.AutomationProperties.SetName(BackButton, back);
        BackButton.Visibility = _page.StartsWith(ChartPrefix) || _page.StartsWith(HwPrefix) || IsCheckPage || IsToolPage || _page == Advice ? Visibility.Visible : Visibility.Collapsed;
        HwComponent? hw = _page.StartsWith(HwPrefix) ? _hardware?.FirstOrDefault(h => HwPrefix + h.Key == _page) : null;

        int chart = _page.StartsWith(ChartPrefix) ? Array.FindIndex(LiveMonitor.Charts, c => ChartPrefix + c.Key == _page) : -1;

        if (_page == Overview)
        {
            PageTitle.Text = L.T("Overview", "Ringkasan");
            PageHost.Children.Add(OverviewPage.Build(summary, _results, _scanning, _scanningCheck, _scanTime, Open,
                _hardware, _samples, _enterDelay, out var refresh, out _heroNya));
            _liveRefresh = refresh;
            var save = new Button { Content = L.T("Save report", "Simpan laporan"), Style = (Style)FindResource("GhostButton"), FontSize = 13, Padding = new Thickness(12, 6, 12, 6), IsEnabled = !_scanning };
            save.Click += (_, _) => SaveReport();
            HeaderTools.Content = save;
        }
        else if (_page == HardwarePageKey)
        {
            PageTitle.Text = "Hardware";
            HeaderTools.Content = RangePicker();
            PageHost.Children.Add(HardwareTabs(live: false));
            var boxes = HardwarePage.Boxes(_hardware, _gridCols, _samples, () => _range, key => Open(HwPrefix + key), out var refresh);
            PageHost.Children.Add(boxes);
            _liveRefresh = refresh;
        }
        else if (_page == StoragePage)
        {
            // Storage: the health check (SMART) for all drives, then the drives themselves
            PageTitle.Text = L.T("Storage", "Penyimpanan");
            if (_results.TryGetValue("Storage", out var sr)) TitleBadge.Content = Ui.Pill(sr.Level);
            var drives = new StackPanel();
            drives.Children.Add(Ui.T(L.T("Drives", "Drive"), 13.5, Ui.Accent2, FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
            foreach (var d in (_hardware ?? []).Where(h => h.Kind == "disk"))
            {
                var row = new DockPanel();
                var chev = Ui.Glyph("\uE76C", 10, Ui.Faint);
                chev.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(chev, Dock.Right);
                row.Children.Add(chev);
                var icon = PartIcon.Create("disk", 16, Ui.Accent);
                icon.Margin = new Thickness(0, 0, 12, 0);
                DockPanel.SetDock(icon, Dock.Left);
                row.Children.Add(icon);
                var text = new StackPanel();
                text.Children.Add(Ui.T(d.Headline, 13.5, Ui.Text, FontWeights.SemiBold, wrap: false));
                text.Children.Add(Ui.T(string.Join(" · ", d.Summary.Take(2)), 12, Ui.Muted, wrap: false));
                row.Children.Add(text);
                var b = new Button { Content = row, Style = (Style)FindResource("NavItem") };
                string key = HwPrefix + d.Key;
                b.Click += (_, _) => Open(key);
                drives.Children.Add(b);
            }
            PageHost.Children.Add(HealthCard("Storage", L.T("Drive health (SMART)", "Kesehatan drive (SMART)")));
            PageHost.Children.Add(Ui.Card(drives));
        }
        else if (hw is not null)
        {
            PageTitle.Text = $"{hw.Title}: {hw.Headline}";
            if (hw.Status is Level hl) TitleBadge.Content = Ui.Pill(hl);
            if (hw.Kind == "cpu") PageHost.Children.Add(HealthCard("Temperature", L.T("Temperatures", "Suhu")));
            if (hw.Kind == "disk" && DriveCards(hw) is { } drive) PageHost.Children.Add(drive);
            PageHost.Children.Add(HardwarePage.Detail(hw, _stats, _gridCols >= 3, out var refresh));
            _liveRefresh = refresh;
        }
        else if (_page.StartsWith(HwPrefix))
        {
            // Specs not read yet (or the component disappeared after a re-read)
            PageTitle.Text = "Hardware";
            PageHost.Children.Add(Ui.Card(Ui.T(L.T("Reading your hardware…", "Membaca hardware…"), 13, Ui.Muted)));
        }
        else if (_page == ChecksPageKey)
        {
            PageTitle.Text = L.T("Logs", "Log");
            PageHost.Children.Add(Ui.T(L.T("What Windows wrote down: serious errors, blue screens and driver problems.", "Yang dicatat Windows: error serius, layar biru, dan masalah driver."), 13, Ui.Muted, margin: new Thickness(4, 0, 0, 10)));
            PageHost.Children.Add(ChecksPage.Build(_results, _scanningCheck, _gridCols >= 3 ? 3 : Math.Min(_gridCols, 2), Open));
        }
        else if (_page == Live)
        {
            PageTitle.Text = "Hardware";
            HeaderTools.Content = RangePicker();
            PageHost.Children.Add(HardwareTabs(live: true));
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = _monitorCols, Margin = new Thickness(-6, -2, -6, 0) };
            for (int i = 0; i < LiveMonitor.Charts.Length; i++)
            {
                var tile = new ChartTile(i, _samples);
                _charts.Add(tile);
                var b = Motion.Press(new Button { Content = tile, Style = (Style)FindResource("Tile") }, hover: 1.015);
                System.Windows.Automation.AutomationProperties.SetName(b, LiveMonitor.Charts[i].Title);
                string key = ChartPrefix + LiveMonitor.Charts[i].Key;
                b.Click += (_, _) => Open(key);
                grid.Children.Add(b);
            }
            PageHost.Children.Add(grid);
            Fit(grid, Math.Ceiling(LiveMonitor.Charts.Length / (double)_monitorCols) * 180);
        }
        else if (chart >= 0)
        {
            PageTitle.Text = LiveMonitor.Charts[chart].Title;
            HeaderTools.Content = RangePicker();
            PageHost.Children.Add(Ui.Card(_chartDetail = new ChartDetail(chart, _samples)));
        }
        else if (_page == Advice)
        {
            PageTitle.Text = L.T("All suggestions", "Semua saran");
            var sp = new StackPanel();
            foreach (var a in summary?.Actions ?? []) sp.Children.Add(Ui.Bullet(a.Level, a.Text, tag: a.Category));
            if (sp.Children.Count == 0) sp.Children.Add(Ui.T(_scanning ? L.T("Scanning…", "Memindai…") : L.T("No advice.", "Tidak ada saran."), 13, Ui.Muted));
            PageHost.Children.Add(Ui.Card(sp));
        }
        else if (_page == ToolsPage || IsToolPage)
        {
            RenderToolPage();
        }
        else if (_page == SettingsPage)
        {
            PageTitle.Text = L.T("Settings", "Pengaturan");
            PageHost.Children.Add(SettingsCard());
        }
        else
        {
            PageTitle.Text = Scanner.Title(_page);
            _results.TryGetValue(_page, out var r);
            if (r is not null) TitleBadge.Content = Ui.Pill(r.Level);
            if (_page == "Event Log" && !_scanning)
                HeaderTools.Content = Picker([7, 30, 100], _options.Days, L.T("days", "hari"), async d => { _options = _options with { Days = d }; await ScanAsync(); });
            PageHost.Children.Add(r is not null ? Ui.Card(Details(r))
                : Ui.Card(Ui.T(_page == _scanningCheck ? L.T("Scanning…", "Memindai…") : L.T("Waiting for the scan…", "Menunggu scan…"), 13, Ui.Muted)));
        }
    }

    /// <summary>Tabs at the top of the Hardware page: the part boxes, or every live chart side by side.</summary>
    UIElement HardwareTabs(bool live)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 10) };
        void Tab(string text, string page, bool selected)
        {
            var b = new Button
            {
                Content = Ui.T(text, 13.5, selected ? Ui.Accent : Ui.Text, selected ? FontWeights.SemiBold : FontWeights.Normal, wrap: false),
                Style = (Style)FindResource("NavItem"),
                Background = selected ? Ui.NavSelected : Brushes.Transparent,
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(16, 7, 16, 7),
            };
            System.Windows.Automation.AutomationProperties.SetName(b, text);
            b.Click += (_, _) => Open(page);
            sp.Children.Add(b);
        }
        Tab(L.T("Parts", "Komponen"), HardwarePageKey, !live);
        Tab(L.T("Live charts", "Grafik live"), Live, live);
        return sp;
    }

    ComboBox RangePicker() =>
        Picker([1, 5, 30], (int)_range.TotalMinutes, L.T("min", "menit"), m => { _range = TimeSpan.FromMinutes(m); RefreshCharts(); _liveRefresh?.Invoke(); });

    void RenderNotices()
    {
        NoticeHost.Children.Clear();
        if (_update is { } u)
            Notice(L.T($"{AppInfo.Name} {u.Version.ToString(3)} is available (you have {AppInfo.Version}). Download it and choose Update; your settings are kept.",
                       $"{AppInfo.Name} {u.Version.ToString(3)} sudah tersedia (kamu memakai {AppInfo.Version}). Unduh lalu pilih Update; pengaturan tetap aman."),
                L.T("Download", "Unduh"), _ => { Process.Start(new ProcessStartInfo(u.Url) { UseShellExecute = true }); return Task.CompletedTask; });
        if (!Scanner.IsAdmin)
            Notice(L.T("Without administrator rights, CPU temperature, SMART, and BSOD data can't be read.", "Tanpa hak administrator, suhu CPU, SMART, dan BSOD tidak bisa dibaca."), L.T("Run as admin", "Jalankan sebagai admin"),
                _ => { RestartAsAdmin(); return Task.CompletedTask; });
        else if (!PawnIo.IsInstalled && !_scanning)
            Notice(L.T("CPU temperature needs PawnIO, a free third-party kernel driver (pawnio.eu). Everything else works without it.", "Suhu CPU butuh PawnIO, driver kernel gratis dari pihak ketiga (pawnio.eu). Pemeriksaan lain tetap jalan tanpa PawnIO."),
                L.T("Install PawnIO", "Pasang PawnIO"), InstallPawnIoAsync);
        if (_sensorError is not null) Notice(L.T($"Could not read the sensors: {_sensorError}", $"Sensor gagal dibaca: {_sensorError}"), null, null);
    }

    void Notice(string text, string? button, Func<Button, Task>? onClick)
    {
        var g = new DockPanel();
        if (button is not null)
        {
            var btn = new Button { Content = button, Style = (Style)FindResource("GhostButton"), Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            btn.Click += async (_, _) => await onClick!(btn);
            DockPanel.SetDock(btn, Dock.Right);
            g.Children.Add(btn);
        }
        var t = Ui.T(text, 13);
        t.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(t);
        var card = Ui.Card(g, new Thickness(0, 0, 0, 8), Ui.Soft(Level.Warn));
        card.Padding = new Thickness(14, 6, 8, 6);
        NoticeHost.Children.Add(card);
    }

    UIElement SettingsCard()
    {
        static StackPanel Group(string title, params UIElement[] parts)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.T(title, 15, weight: FontWeights.SemiBold, margin: new Thickness(0, 0, 0, 10)));
            foreach (var p in parts) sp.Children.Add(p);
            return sp;
        }

        var themes = new WrapPanel { Margin = new Thickness(0, 0, -8, -8) };
        foreach (string name in Prefs.Themes) themes.Children.Add(ThemeButton(name));

        var lang = new ComboBox { FontSize = 13, Width = 200, HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = !_scanning };
        foreach (var (code, name) in L.Languages)
            lang.Items.Add(new ComboBoxItem { Content = name, Tag = code, IsSelected = code == L.Code });
        lang.SelectionChanged += async (_, _) => { if (lang.SelectedItem is ComboBoxItem { Tag: string code }) await SetLanguageAsync(code); };

        var upd = new CheckBox
        {
            Content = Ui.T(L.T("Check for a new version when Nyanitor starts", "Cek versi baru saat Nyanitor dibuka"), 13),
            IsChecked = Prefs.Current.CheckUpdates, Style = (Style)FindResource("Check"), FontWeight = FontWeights.Normal,
        };
        upd.Click += (_, _) => Prefs.Update(p => p with { CheckUpdates = upd.IsChecked == true });

        Button Ghost(string text, Action click)
        {
            var b = Motion.Press(new Button { Content = text, Style = (Style)FindResource("GhostButton"), FontSize = 13, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Left });
            b.Click += (_, _) => click();
            return b;
        }

        var left = new StackPanel();
        left.Children.Add(Ui.Card(Group(L.T("Theme", "Tema"), themes)));
        left.Children.Add(Ui.Card(Group("Language / Bahasa", lang)));
        var right = new StackPanel();
        right.Children.Add(Ui.Card(Group(L.T("Updates", "Update"), upd,
            Ui.T(L.T($"Asks github.com/{AppInfo.Repo} for the latest release. Nothing about your PC is sent; nothing is downloaded by itself. You have version {AppInfo.Version}.",
                     $"Bertanya ke github.com/{AppInfo.Repo} soal rilis terbaru. Tidak ada data PC yang dikirim; tidak ada yang diunduh otomatis. Versimu: {AppInfo.Version}."),
                 12.5, Ui.Muted, margin: new Thickness(30, 6, 0, 0)))));
        right.Children.Add(Ui.Card(Group("Log",
            Ui.T(L.T("The log (nyanitor.log) records errors and checks that couldn't be read. Attach it when you report a bug; your Windows user name and PC name are left out.",
                     "Log (nyanitor.log) mencatat error dan pemeriksaan yang gagal dibaca. Lampirkan saat melaporkan bug; nama user Windows dan nama PC tidak ikut tercatat."),
                 12.5, Ui.Muted, margin: new Thickness(0, 0, 0, 10)),
            Ghost(L.T("Open log folder", "Buka folder log"), OpenLogFolder))));
        right.Children.Add(Ui.Card(Group(AppInfo.Name, Ghost(L.T("About & licenses", "Tentang & lisensi"), ShowAbout))));

        var columns = new System.Windows.Controls.Primitives.UniformGrid { Columns = _gridCols >= 2 ? 2 : 1, Margin = new Thickness(-7, 0, -7, 0) };
        foreach (var side in new[] { left, right })
        {
            side.Margin = new Thickness(7, 0, 7, 0);
            columns.Children.Add(side);
        }
        return columns;
    }

    /// <summary>A small window in the colors of a theme; click to use it.</summary>
    Button ThemeButton(string name)
    {
        var c = Theme.Get(name);
        var parts = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (width, color, line) in new[] { (30.0, c.Card, 1), (14.0, c.Accent, 0), (14.0, c.Accent2, 0) })
            parts.Children.Add(new Border { Width = width, Height = 14, CornerRadius = new CornerRadius(7), Background = color, BorderBrush = c.CardBorder, BorderThickness = new Thickness(line), Margin = new Thickness(3, 0, 3, 0) });
        bool chosen = name == Theme.Name;
        var label = Ui.T(name, 12.5, weight: chosen ? FontWeights.SemiBold : FontWeights.Normal, margin: new Thickness(0, 6, 0, 0));
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var sp = new StackPanel();
        sp.Children.Add(new Border { Width = 94, Height = 32, CornerRadius = new CornerRadius(10), Background = c.Bg, BorderBrush = c.CardBorder, BorderThickness = new Thickness(1), Child = parts });
        sp.Children.Add(label);
        var b = Motion.Press(new Button { Content = sp, Style = (Style)FindResource("GhostButton"), Padding = new Thickness(6, 6, 6, 5), Margin = new Thickness(0, 0, 8, 8) });
        if (chosen) b.BorderBrush = Ui.Accent;
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += (_, _) => { if (name != Theme.Name) SetTheme(name); };
        return b;
    }

    static void OpenLogFolder
()
    {
        try
        {
            Directory.CreateDirectory(Log.Dir);
            string args = File.Exists(Log.FilePath) ? $"/select,\"{Log.FilePath}\"" : $"\"{Log.Dir}\"";
            Process.Start("explorer.exe", args);
        }
        catch (Exception e) { Log.Error("Open log folder", e); }
    }

    static ComboBox Picker(int[] values, int current, string unit, Action<int> changed)
    {
        var c = new ComboBox { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
        if (!values.Contains(current)) values = [.. values.Append(current).Order()];
        foreach (int v in values) c.Items.Add(new ComboBoxItem { Content = $"{v} {unit}", Tag = v, IsSelected = v == current });
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem { Tag: int v }) changed(v); };
        return c;
    }

    UIElement Details(CheckResult r)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.T(r.Verdict, 15, weight: FontWeights.SemiBold, margin: new Thickness(0, 0, 0, 6)));
        foreach (var n in r.Notices) sp.Children.Add(Ui.T(n, 13, Ui.Color(Level.Warn), margin: new Thickness(0, 0, 0, 6)));
        foreach (var f in r.Findings.OrderByDescending(f => f.Level)) sp.Children.Add(Ui.Bullet(f.Level, f.Text, 13));
        foreach (var s in r.Sections) sp.Children.Add(SectionView(s));
        return sp;
    }

    UIElement SectionView(Section s)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        if (s.Level is { } lv)
        {
            var dot = Ui.Dot(lv);
            dot.Margin = new Thickness(0, 0, 10, 0);
            title.Children.Add(dot);
        }
        title.Children.Add(Ui.T(s.Title, 13.5, Ui.Accent2, FontWeights.SemiBold));
        sp.Children.Add(title);

        if (s.Rows.Count > 0)
            sp.Children.Add(RowsGrid(s.Rows));

        if (s.Code.Count > 0)
        {
            if (s.CodeCaption is not null)
                sp.Children.Add(Ui.T(s.CodeCaption, 12.5, Ui.Muted, margin: new Thickness(0, 0, 0, 8)));

            string code = string.Join(Environment.NewLine, s.Code);
            var box = new TextBox
            {
                Text = code,
                IsReadOnly = true,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 12.5,
                Background = Ui.CodeBg,
                Foreground = Ui.Text,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(12, 10, 12, 10),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
            var copy = new Button { Content = L.T("Copy all", "Salin semua"), Style = (Style)FindResource("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            copy.Click += (_, _) =>
            {
                Clipboard.SetText(code);
                copy.Content = L.T("Copied ✓", "Tersalin ✓");
            };
            sp.Children.Add(new Border { CornerRadius = new CornerRadius(14), ClipToBounds = true, Child = box });
            sp.Children.Add(copy);
        }

        return sp;
    }

    /// <param name="labelWidth">Width of the label column (narrower when specs sit next to the sensors).</param>
    internal static Grid RowsGrid(List<Row> rows, double labelWidth = 230)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        g.ColumnDefinitions.Add(new ColumnDefinition());

        int i = 0;
        foreach (var row in rows)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            if (row.Sub)
            {
                var sub = Ui.T(row.Value, 12.5,
                    row.Level is Level.Warn or Level.Bad ? Ui.Color(row.Level.Value) : Ui.Muted,
                    margin: new Thickness(0, 0, 0, 4));
                Grid.SetRow(sub, i);
                Grid.SetColumn(sub, 1);
                g.Children.Add(sub);
                i++;
                continue;
            }

            // Thin divider between main rows
            if (i > 0)
            {
                var line = new Border { BorderBrush = Ui.Divider, BorderThickness = new Thickness(0, 1, 0, 0), VerticalAlignment = VerticalAlignment.Top };
                Grid.SetRow(line, i);
                Grid.SetColumnSpan(line, 2);
                g.Children.Add(line);
            }

            var label = Ui.T(row.Label, 13, Ui.Muted, margin: new Thickness(0, 7, 12, 7), wrap: false);
            label.ToolTip = row.Label;
            Grid.SetRow(label, i);
            g.Children.Add(label);

            var value = new DockPanel { Margin = new Thickness(0, 7, 0, 7) };
            if (row.Level is { } lv && lv != Level.Unknown)
            {
                var dot = Ui.Dot(lv, 7);
                dot.Margin = new Thickness(0, 0, 8, 0);
                value.Children.Add(dot);
            }
            var fg = row.Level switch
            {
                Level.Warn or Level.Bad => Ui.Color(row.Level.Value),
                Level.Unknown => Ui.Muted,
                _ => Ui.Text,
            };
            var vt = Ui.T(row.Value, 13, fg, row.Level is Level.Warn or Level.Bad ? FontWeights.SemiBold : FontWeights.Normal);
            // Official vendor link: clickable, opens in the browser (the app never downloads anything)
            if (row.Value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(row.Value, UriKind.Absolute, out var uri))
            {
                vt.Inlines.Clear();
                var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(row.Value)) { NavigateUri = uri, Foreground = Ui.Accent2 };
                link.RequestNavigate += (_, e) => Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
                vt.Inlines.Add(link);
            }
            value.Children.Add(vt);
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 1);
            g.Children.Add(value);
            i++;
        }
        return g;
    }

    // ---------------- Misc ----------------

    async Task InstallPawnIoAsync(Button btn)
    {
        btn.IsEnabled = false;
        btn.Content = L.T("Installing…", "Memasang…");
        bool started = await PawnIo.InstallAsync();
        Log.Info($"PawnIO install: winget started {started}, installed {PawnIo.IsInstalled}");
        if (PawnIo.IsInstalled)
        {
            await Task.Run(SensorHub.Close); // reopen so the new driver is used
            await ScanAsync();
            return;
        }

        btn.IsEnabled = true;
        btn.Content = L.T("Install PawnIO", "Pasang PawnIO");
        if (MessageBox.Show(this,
                (started ? L.T("PawnIO was not installed.", "PawnIO belum terpasang.") : L.T("winget is not available on this PC.", "winget tidak tersedia di PC ini.")) + L.T("\n\nOpen the official site to install it manually?", "\n\nBuka situs resminya untuk memasang manual?"),
                AppInfo.Name, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Process.Start(new ProcessStartInfo(PawnIo.Website) { UseShellExecute = true });
    }

    void ShowAbout()
    {
        static string Text(string file)
        {
            using var s = typeof(MainWindow).Assembly.GetManifestResourceStream(file)!;
            return new StreamReader(s).ReadToEnd();
        }
        var box = new TextBox
        {
            Text = Text($"about.{L.Code}.txt").Replace("{version}", AppInfo.Version) + Text("licenses.txt"), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            Padding = new Thickness(18), BorderThickness = new Thickness(0), Background = Theme.P.Card, Foreground = Ui.Text,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        var about = new Window { Title = L.T($"About {AppInfo.Name}", $"Tentang {AppInfo.Name}"), Owner = this, Width = 640, Height = 560, Content = box,
                                 FontFamily = FontFamily, FontSize = 13, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        about.SourceInitialized += (_, _) => Theme.Frame(about);
        about.ShowDialog();
    }

    void RestartAsAdmin()
    {
        try
        {
            var exe = Environment.ProcessPath!;
            // Let go of the single-instance lock first, or the new admin copy would hand over to us and quit
            Log.Info("Restarting as administrator");
            SingleInstance.Release();
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // User clicked "No" on the UAC prompt — keep the app running (and be the one instance again)
            SingleInstance.Claim();
        }
    }

    // ---------------- Testing ----------------

    public void OpenForTest(string page) => Open(page);
    public void ShowUpdateForTest() { _update = new(new Version(9, 9, 9), $"https://github.com/{AppInfo.Repo}/releases"); Render(); }
    public void HoverForTest() { if (_charts.Count > 0) _charts[0].Chart.HoverAt(0.85); }

    /// <summary>Save the view as a PNG (for testing without showing the window).</summary>
    public void RenderTo(string path, int width, int height)
    {
        // Several passes: SizeChanged can rebuild the page (narrow sidebar / chart columns), then the grid is fitted
        for (int i = 0; i < 3; i++)
        {
            Root.Measure(new Size(width, height));
            Root.Arrange(new Rect(0, 0, width, height));
            Root.UpdateLayout();
            ApplyFit();
            MovePill(animate: false);
        }

        var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(Root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
