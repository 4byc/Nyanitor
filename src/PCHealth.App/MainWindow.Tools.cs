using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using PCHealth.Core;

namespace PCHealth.App;

/// <summary>
/// The Tools section: drive speed test, CPU stress test, Windows' memory test, and the report export.
/// Also the drive health cards (SMART table, health score, history) shown on each drive's page.
/// </summary>
public partial class MainWindow
{
    const string ToolsPage = "Tools", SpeedPage = "tool:speed", StressPage = "tool:stress", MemoryPage = "tool:memory";
    static readonly string[] ToolPages = [SpeedPage, StressPage, MemoryPage];
    const long BenchFileSize = 1L << 30;
    static readonly TimeSpan BenchPerTest = TimeSpan.FromSeconds(5);

    bool IsToolPage => ToolPages.Contains(_page);

    static string ToolTitle(string page) => page switch
    {
        SpeedPage => L.T("Drive speed", "Kecepatan drive"),
        StressPage => L.T("CPU stress test", "Stress test CPU"),
        _ => L.T("Memory test", "Tes memori"),
    };

    // Drive speed test
    string? _benchDrive, _benchStep, _benchFor, _benchError;
    CancellationTokenSource? _benchCts;
    readonly List<BenchResult> _bench = [];

    // CPU stress test
    CpuStress? _stress;
    DispatcherTimer? _stressTimer;
    DateTime _stressStart;
    TimeSpan _stressDuration = StressGuard.Durations[0];
    readonly List<float> _stressTemps = [];
    float? _stressMax;
    int _stressBlind, _stressWhea, _stressTicks;
    bool _wheaBusy;
    string? _stressResult;
    Level? _stressLevel;
    Action? _stressView;

    // Memory test
    MemoryDiag.Result? _memResult;
    bool _memRead;

    /// <summary>Stop anything still running when the window closes.</summary>
    void StopTools()
    {
        _benchCts?.Cancel();
        if (_stress is not null) EndStress(StressStop.User);
    }

    // ---------------- Sidebar ----------------

    void ToolsTree()
    {
        for (int i = 0; i < ToolPages.Length; i++)
        {
            string p = ToolPages[i];
            string kind = p switch { SpeedPage => "disk", StressPage => "cpu", _ => "memory" };
            string text = ToolTitle(p);
            if (p == SpeedPage && _benchCts is not null) text += " ⋯";
            if (p == StressPage && _stress is not null) text += $" · {Elapsed(DateTime.Now - _stressStart)}";
            Level? lv = p == StressPage ? _stressLevel : p == MemoryPage && _memResult is { } m ? (m.ErrorsFound ? Level.Bad : null) : null;
            Nav.Children.Add(TreeItem(p, PartIcon.Create(kind, 13, _page == p ? Ui.Accent : Ui.Muted), text, _page == p, [], i == ToolPages.Length - 1, lv));
        }
    }

    static string Elapsed(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    // ---------------- Pages ----------------

    void RenderToolPage()
    {
        if (_page == ToolsPage) ToolsOverview();
        else if (_page == SpeedPage) SpeedTestPage();
        else if (_page == StressPage) StressTestPage();
        else MemoryTestPage();
    }

    void ToolsOverview()
    {
        PageTitle.Text = L.T("Tools", "Alat");
        PageHost.Children.Add(Ui.T(L.T("Tests you start yourself. Each one explains what it does before it runs.", "Tes yang kamu jalankan sendiri. Masing-masing menjelaskan apa yang dilakukan sebelum mulai."),
                                   13, Ui.Muted, margin: new Thickness(4, 0, 0, 10)));
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = _gridCols >= 3 ? 2 : 1, Margin = new Thickness(-6, 0, -6, 0) };
        void Tile(string kind, string title, string text, string last, Action open)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Ui.T(title, 17, Ui.Text, FontWeights.SemiBold, new Thickness(0, 0, 0, 4), wrap: false));
            sp.Children.Add(Ui.T(text, 12.5, Ui.Muted));
            if (last.Length > 0) sp.Children.Add(Ui.T(last, 12.5, Ui.Accent2, margin: new Thickness(0, 6, 0, 0)));
            var picture = new Stage(PartIcon.Create(kind, 38, Ui.Accent), 100, Theme.P.NavSelected, speed: 6, drift: 2) { Margin = new Thickness(0, 0, 18, 0) };
            var body = new DockPanel { MinHeight = 130 };
            DockPanel.SetDock(picture, Dock.Left);
            body.Children.Add(picture);
            body.Children.Add(sp);
            var b = Motion.Press(new Button { Content = body, Style = (Style)FindResource("Tile") }, hover: 1.015);
            b.MouseEnter += (_, _) => Motion.Size(picture, 1.07, 320);
            b.MouseLeave += (_, _) => Motion.Size(picture, 1, 260);
            System.Windows.Automation.AutomationProperties.SetName(b, title);
            b.Click += (_, _) => open();
            grid.Children.Add(b);
        }
        Tile("disk", ToolTitle(SpeedPage), L.T("Read and write speed of a drive, like a benchmark. About a minute.", "Kecepatan baca dan tulis sebuah drive, seperti benchmark. Sekitar satu menit."),
             _bench.Count > 0 ? L.T($"{_benchFor} · read {_bench[0].ReadMBps:N0} MB/s, write {_bench[0].WriteMBps:N0} MB/s", $"{_benchFor} · baca {_bench[0].ReadMBps:N0} MB/s, tulis {_bench[0].WriteMBps:N0} MB/s") : "", () => Open(SpeedPage));
        Tile("cpu", ToolTitle(StressPage), L.T("Full CPU load for 1–5 minutes, watching temperature and errors. Stops by itself at 90 °C.", "Beban penuh CPU selama 1–5 menit, sambil memantau suhu dan error. Berhenti sendiri di 90 °C."),
             _stressResult ?? "", () => Open(StressPage));
        Tile("memory", ToolTitle(MemoryPage), L.T("Windows' own RAM test. Runs at the next restart.", "Tes RAM bawaan Windows. Berjalan saat restart berikutnya."),
             _memResult is { } m ? (m.ErrorsFound ? L.T("Last test found errors", "Tes terakhir menemukan error") : L.T($"Last test {m.Time:dd MMM}: no errors", $"Tes terakhir {m.Time:dd MMM}: tidak ada error")) : "", () => Open(MemoryPage));
        Tile("logs", L.T("Save a report", "Simpan laporan"), L.T("Everything Nyanitor found in one HTML file, for a forum post or a technician. No serial numbers, user name or PC name.", "Semua temuan Nyanitor dalam satu file HTML, untuk forum atau teknisi. Tanpa nomor seri, nama user, atau nama PC."),
             "", SaveReport);
        PageHost.Children.Add(grid);
        if (!_memRead) ReadMemoryResult();
    }

    // ---------------- Drive speed ----------------

    void SpeedTestPage()
    {
        PageTitle.Text = ToolTitle(SpeedPage);
        var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToList();
        _benchDrive ??= drives.FirstOrDefault(d => System.IO.Path.GetPathRoot(Environment.SystemDirectory)?.Equals(d.Name, StringComparison.OrdinalIgnoreCase) == true)?.Name ?? drives.FirstOrDefault()?.Name;
        var drive = drives.FirstOrDefault(d => d.Name == _benchDrive);
        bool running = _benchCts is not null;

        var top = new StackPanel();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var pick = new ComboBox { FontSize = 13, MinWidth = 260, IsEnabled = !running, VerticalAlignment = VerticalAlignment.Center };
        foreach (var d in drives)
        {
            string label = $"{d.Name.TrimEnd('\\')} {(string.IsNullOrWhiteSpace(d.VolumeLabel) ? "" : d.VolumeLabel + " ")}· {Fmt.Bytes(d.TotalSize)}, {Fmt.Bytes(d.AvailableFreeSpace)} {L.T("free", "kosong")}";
            pick.Items.Add(new ComboBoxItem { Content = label, Tag = d.Name, IsSelected = d.Name == _benchDrive });
        }
        pick.SelectionChanged += (_, _) => { if (pick.SelectedItem is ComboBoxItem { Tag: string n }) { _benchDrive = n; Render(); } };
        row.Children.Add(pick);
        bool room = drive is not null && DiskBench.HasRoom(drive.AvailableFreeSpace, drive.TotalSize, BenchFileSize);
        var start = new Button
        {
            Content = running ? L.T("Cancel", "Batal") : L.T("Start test", "Mulai tes"),
            Style = (Style)FindResource(running ? "GhostButton" : "PrimaryButton"), Margin = new Thickness(12, 0, 0, 0),
            IsEnabled = running || (room && _stress is null), Padding = running ? new Thickness(14, 7, 14, 7) : new Thickness(14, 9, 14, 9),
        };
        start.Click += async (_, _) => { if (_benchCts is not null) _benchCts.Cancel(); else await RunBenchAsync(); };
        row.Children.Add(start);
        top.Children.Add(row);
        string note = drive is not null && !room
            ? L.T("Not enough free space on this drive for a safe test (it needs 1 GB plus 5% of the drive left over).", "Ruang kosong drive ini tidak cukup untuk tes yang aman (butuh 1 GB plus sisa 5% dari drive).")
            : _stress is not null ? L.T("Wait for the stress test to finish first.", "Tunggu stress test selesai dulu.")
            : L.T("Writes a 1 GB temporary file with Windows' cache turned off, then reads and writes it for 5 seconds per test. In total it writes at most about 5 GB, a tiny part of what an SSD is rated for. The file is deleted when the test ends. Close other programs for steady numbers.",
                  "Menulis file sementara 1 GB dengan cache Windows dimatikan, lalu membaca dan menulisnya 5 detik per tes. Totalnya menulis paling banyak sekitar 5 GB, sangat kecil dibanding daya tahan SSD. File dihapus saat tes selesai. Tutup program lain supaya angkanya stabil.");
        top.Children.Add(Ui.T(note, 12.5, drive is not null && !room ? Ui.Color(Level.Warn) : Ui.Muted, margin: new Thickness(0, 10, 0, 0)));
        if (_benchError is not null) top.Children.Add(Ui.T(_benchError, 12.5, Ui.Color(Level.Bad), margin: new Thickness(0, 6, 0, 0)));
        PageHost.Children.Add(Ui.Card(top));

        // Results: one row per test, read and write side by side
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Cell(UIElement e, int r, int c) { Grid.SetRow(e, r); Grid.SetColumn(e, c); g.Children.Add(e); }
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Cell(Ui.T(_benchFor is null ? L.T("Results", "Hasil") : L.T($"Results · {_benchFor}", $"Hasil · {_benchFor}"), 13.5, Ui.Accent2, FontWeights.SemiBold), 0, 0);
        Cell(Ui.T(L.T("Read", "Baca"), 12.5, Ui.Muted), 0, 1);
        Cell(Ui.T(L.T("Write", "Tulis"), 12.5, Ui.Muted), 0, 2);
        for (int i = 0; i < DiskBench.Tests.Length; i++)
        {
            var t = DiskBench.Tests[i];
            var res = _bench.FirstOrDefault(b => b.Test == t);
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            bool now = running && _benchStep == t.Name;
            var name = new StackPanel { Margin = new Thickness(0, 10, 0, 10) };
            name.Children.Add(Ui.T(t.Name, 14, now ? Ui.Accent : Ui.Text, FontWeights.SemiBold, wrap: false));
            name.Children.Add(Ui.T(t.Sequential ? L.T("big files, in order", "file besar, berurutan") : L.T("small blocks, random (like Windows and games)", "blok kecil, acak (seperti Windows dan game)"), 11.5, Ui.Muted));
            Cell(name, i + 1, 0);
            string Value(double mbps, double iops) => res is null ? (now ? "…" : "–") : t.Sequential ? $"{mbps:N0} MB/s" : $"{mbps:N0} MB/s";
            Cell(Big(Value(res?.ReadMBps ?? 0, res?.ReadIops ?? 0), res is not null && !t.Sequential ? $"{res.ReadIops:N0} IOPS" : null), i + 1, 1);
            Cell(Big(Value(res?.WriteMBps ?? 0, res?.WriteIops ?? 0), res is not null && !t.Sequential ? $"{res.WriteIops:N0} IOPS" : null), i + 1, 2);
        }
        var resultsBox = new StackPanel();
        resultsBox.Children.Add(g);
        if (running) resultsBox.Children.Add(Ui.T(_benchStep == "prepare" ? L.T("Writing the test file…", "Menulis file tes…") : L.T($"Testing {_benchStep}…", $"Menguji {_benchStep}…"), 12.5, Ui.Accent, margin: new Thickness(0, 6, 0, 0)));
        PageHost.Children.Add(Ui.Card(resultsBox));

        static UIElement Big(string value, string? sub)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Ui.T(value, 18, Ui.Text, FontWeights.SemiBold, wrap: false));
            if (sub is not null) sp.Children.Add(Ui.T(sub, 11.5, Ui.Muted, wrap: false));
            return sp;
        }
    }

    async Task RunBenchAsync()
    {
        if (_benchDrive is null) return;
        if (MessageBox.Show(this, L.T($"Test the speed of drive {_benchDrive.TrimEnd('\\')}?\n\nThis writes a 1 GB temporary file (at most about 5 GB in total) and takes about a minute. The drive will be busy meanwhile.",
                                      $"Uji kecepatan drive {_benchDrive.TrimEnd('\\')}?\n\nIni menulis file sementara 1 GB (total paling banyak sekitar 5 GB) dan butuh sekitar satu menit. Drive akan sibuk selama tes."),
                            AppInfo.Name, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        _benchCts = new CancellationTokenSource();
        _bench.Clear();
        _benchError = null;
        _benchFor = _benchDrive.TrimEnd('\\');
        string folder = DiskBench.FolderFor(_benchDrive);
        Log.Info($"Speed test started on {_benchFor}");
        Render();
        try
        {
            await DiskBench.RunAsync(folder, BenchFileSize, BenchPerTest,
                step => Dispatcher.BeginInvoke(() => { _benchStep = step; Render(); }),
                r => Dispatcher.BeginInvoke(() => { _bench.Add(r); Render(); }),
                _benchCts.Token);
        }
        catch (OperationCanceledException) { _benchError = L.T("Cancelled. The test file was deleted.", "Dibatalkan. File tes sudah dihapus."); }
        catch (Exception e)
        {
            Log.Error("Speed test", e);
            _benchError = L.T($"The test stopped: {e.Message}", $"Tes berhenti: {e.Message}");
        }
        _benchCts.Dispose();
        _benchCts = null;
        _benchStep = null;
        Render();
    }

    // ---------------- CPU stress ----------------

    float? CpuTemp(out float? load)
    {
        load = null;
        if (_samples.Count == 0) return null;
        var s = _samples[^1];
        if (DateTime.Now - s.Time > TimeSpan.FromSeconds(2.5)) return null; // stale = not reading
        load = s.Values[1][0];
        return s.Values[0][0];
    }

    void StressTestPage()
    {
        PageTitle.Text = ToolTitle(StressPage);
        bool running = _stress is not null;
        if (_stressLevel is Level sl && !running)
            TitleBadge.Content = Ui.Pill(sl, sl switch
            {
                Level.Ok => L.T("Stable", "Stabil"),
                Level.Warn => L.T("Too hot", "Terlalu panas"),
                Level.Bad => L.T("Unstable", "Tidak stabil"),
                _ => L.T("Stopped", "Dihentikan"),
            });
        float? temp = CpuTemp(out var load);
        string? blocker = !Scanner.IsAdmin ? L.T("Needs administrator rights: without them the CPU temperature can't be watched, and the test never runs blind.", "Butuh hak administrator: tanpanya suhu CPU tidak bisa dipantau, dan tes tidak pernah berjalan tanpa pantauan suhu.")
            : !running && temp is null ? L.T("The CPU temperature can't be read right now (PawnIO may be missing), so the test can't start. It never runs without watching the temperature.", "Suhu CPU belum terbaca (mungkin PawnIO belum terpasang), jadi tes tidak bisa dimulai. Tes tidak pernah berjalan tanpa memantau suhu.")
            : !running && StressGuard.OnBattery() ? L.T("The PC is on battery. Plug it in first.", "PC sedang memakai baterai. Colokkan charger dulu.")
            : !running && _benchCts is not null ? L.T("Wait for the speed test to finish first.", "Tunggu tes kecepatan selesai dulu.")
            : null;

        var top = new StackPanel();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (!running)
        {
            var dur = new ComboBox { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, MinWidth = 110 };
            foreach (var d in StressGuard.Durations)
                dur.Items.Add(new ComboBoxItem { Content = L.T($"{d.TotalMinutes:0} min", $"{d.TotalMinutes:0} menit"), Tag = d, IsSelected = d == _stressDuration });
            dur.SelectionChanged += (_, _) => { if (dur.SelectedItem is ComboBoxItem { Tag: TimeSpan t }) _stressDuration = t; };
            row.Children.Add(dur);
        }
        var go = new Button
        {
            Content = running ? L.T("Stop", "Hentikan") : L.T("Start test", "Mulai tes"),
            Style = (Style)FindResource("PrimaryButton"), Margin = new Thickness(running ? 0 : 12, 0, 0, 0), IsEnabled = running || blocker is null,
        };
        go.Click += (_, _) => { if (_stress is not null) EndStress(StressStop.User); else StartStress(); };
        row.Children.Add(go);
        top.Children.Add(row);
        if (blocker is not null && !running) top.Children.Add(Ui.T(blocker, 12.5, Ui.Color(Level.Warn), margin: new Thickness(0, 10, 0, 0)));
        top.Children.Add(Ui.T(L.T("Loads every CPU core with ordinary math and checks every answer. It stops by itself if the CPU reaches 90 °C, if Windows logs a hardware error, if an answer comes out wrong, if the temperature can't be read for 3 seconds, or if a laptop goes on battery. Save your work first: an unstable PC can crash under load.",
                                  "Membebani semua core CPU dengan perhitungan biasa dan memeriksa setiap jawabannya. Berhenti sendiri jika CPU mencapai 90 °C, Windows mencatat error hardware, ada jawaban yang salah, suhu tidak terbaca 3 detik, atau laptop memakai baterai. Simpan pekerjaanmu dulu: PC yang tidak stabil bisa crash saat dibebani."),
                              12.5, Ui.Muted, margin: new Thickness(0, 10, 0, 0)));
        PageHost.Children.Add(Ui.Card(top));

        // Live view: temperature now / highest / load / time, and the temperature line
        var stats = new System.Windows.Controls.Primitives.UniformGrid { Columns = _gridCols >= 2 ? 4 : 2 };
        TextBlock Stat(string label)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            sp.Children.Add(Ui.T(label, 12, Ui.Muted, wrap: false));
            var v = Ui.T("–", 22, Ui.Text, FontWeights.SemiBold, wrap: false);
            sp.Children.Add(v);
            stats.Children.Add(sp);
            return v;
        }
        var tNow = Stat(L.T("CPU temperature", "Suhu CPU"));
        var tMax = Stat(L.T("Highest", "Tertinggi"));
        var tLoad = Stat(L.T("CPU load", "Beban CPU"));
        var tTime = Stat(L.T("Time", "Waktu"));
        var line = new Polyline { Stroke = Ui.Accent, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        var limit = new Line { Stroke = Ui.Color(Level.Bad), StrokeThickness = 1, StrokeDashArray = [4, 4] };
        var canvas = new Canvas { Height = 120, Margin = new Thickness(0, 14, 0, 0), ClipToBounds = true };
        canvas.Children.Add(limit);
        canvas.Children.Add(line);
        var live = new StackPanel();
        live.Children.Add(stats);
        live.Children.Add(canvas);
        live.Children.Add(Ui.T(L.T("Temperature during the test (dashed line: 90 °C stop)", "Suhu selama tes (garis putus-putus: batas 90 °C)"), 11.5, Ui.Muted, margin: new Thickness(0, 4, 0, 0)));
        var result = Ui.T(_stressResult ?? "", 14, _stressLevel is Level rl ? Ui.Color(rl) : Ui.Text, FontWeights.SemiBold, new Thickness(0, 12, 0, 0));
        if (_stressResult is not null && !running) live.Children.Add(result);
        PageHost.Children.Add(Ui.Card(live));

        void Draw()
        {
            float? now = CpuTemp(out var ld);
            tNow.Text = now is float n ? $"{n:0} °C" : "–";
            tNow.Foreground = now >= 80 ? Ui.Color(Level.Warn) : Ui.Text;
            tMax.Text = _stressMax is float m ? $"{m:0} °C" : "–";
            tLoad.Text = ld is float l ? $"{l:0} %" : "–";
            tTime.Text = _stress is not null ? $"{Elapsed(DateTime.Now - _stressStart)} / {Elapsed(_stressDuration)}" : _stressTemps.Count > 0 ? Elapsed(TimeSpan.FromSeconds(_stressTemps.Count)) : "–";
            double w = canvas.ActualWidth > 0 ? canvas.ActualWidth : 600, h = canvas.Height;
            const double Lo = 30, Hi = 100;
            double Y(double v) => h - (Math.Clamp(v, Lo, Hi) - Lo) / (Hi - Lo) * h;
            limit.X1 = 0; limit.X2 = w; limit.Y1 = limit.Y2 = Y(StressGuard.MaxCpuTemp);
            int total = Math.Max((int)_stressDuration.TotalSeconds, _stressTemps.Count);
            var pts = new PointCollection();
            for (int i = 0; i < _stressTemps.Count; i++) pts.Add(new Point(total <= 1 ? 0 : i * w / (total - 1), Y(_stressTemps[i])));
            line.Points = pts;
        }
        _stressView = Draw;
        _liveRefresh = Draw;
        canvas.SizeChanged += (_, _) => Draw();
        Draw();
    }

    void StartStress()
    {
        if (MessageBox.Show(this, L.T($"Start the CPU stress test for {_stressDuration.TotalMinutes:0} min?\n\nThe CPU will run at full load and get hot. The test stops by itself at 90 °C or on any error. Save your work first: if the PC is unstable it can crash.",
                                      $"Mulai stress test CPU selama {_stressDuration.TotalMinutes:0} menit?\n\nCPU akan bekerja penuh dan menjadi panas. Tes berhenti sendiri di 90 °C atau saat ada error. Simpan pekerjaanmu dulu: jika PC tidak stabil, PC bisa crash."),
                            AppInfo.Name, MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        _stressTemps.Clear();
        _stressMax = null;
        _stressBlind = _stressWhea = _stressTicks = 0;
        _stressResult = null;
        _stressLevel = null;
        _stressStart = DateTime.Now;
        _stress = new CpuStress();
        _stress.Start(Environment.ProcessorCount);
        Log.Info($"Stress test started: {Environment.ProcessorCount} threads, {_stressDuration.TotalMinutes:0} min");
        _stressTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _stressTimer.Tick += (_, _) => StressTick();
        _stressTimer.Start();
        Render();
    }

    void StressTick()
    {
        if (_stress is null) return;
        _stressTicks++;
        float? temp = CpuTemp(out _);
        _stressBlind = temp is null ? _stressBlind + 1 : 0;
        if (temp is float t)
        {
            _stressTemps.Add(t);
            if (_stressMax is null || t > _stressMax) _stressMax = t;
        }
        if (_stressTicks % 5 == 0 && !_wheaBusy)
        {
            _wheaBusy = true;
            var since = _stressStart;
            Task.Run(() => StressGuard.HardwareErrorsSince(since)).ContinueWith(x => { _stressWhea = x.Result; _wheaBusy = false; }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        var stop = StressGuard.Check(DateTime.Now - _stressStart, _stressDuration, temp, _stressBlind, StressGuard.OnBattery(), _stressWhea, _stress.CalculationError);
        if (stop is StressStop s) { EndStress(s); return; }
        if (_page == StressPage) _stressView?.Invoke();
        else RenderSidebar(); // the sidebar shows the running time
    }

    void EndStress(StressStop why)
    {
        _stressTimer?.Stop();
        _stressTimer = null;
        var stress = _stress;
        _stress = null;
        stress?.Dispose();
        var ran = DateTime.Now - _stressStart;
        string max = _stressMax is float m ? $"{m:0} °C" : "–";
        // A hardware error found right at the end still counts
        if (why is StressStop.Finished or StressStop.User && StressGuard.HardwareErrorsSince(_stressStart) > 0) why = StressStop.HardwareError;
        (_stressLevel, _stressResult) = why switch
        {
            StressStop.Finished => (Level.Ok, L.T($"Stable: {Elapsed(ran)} at full load, highest {max}, no errors.", $"Stabil: {Elapsed(ran)} beban penuh, tertinggi {max}, tanpa error.")),
            StressStop.User => (Level.Unknown, L.T($"Stopped by you after {Elapsed(ran)}. Highest {max}, no errors so far.", $"Kamu hentikan setelah {Elapsed(ran)}. Tertinggi {max}, belum ada error.")),
            StressStop.TooHot => (Level.Warn, L.T($"Stopped at {max} after {Elapsed(ran)}: the cooling can't keep up with full load. Check the CPU cooler, its fan and the case airflow.", $"Berhenti di {max} setelah {Elapsed(ran)}: pendingin tidak mampu menahan beban penuh. Periksa cooler CPU, kipasnya, dan aliran udara casing.")),
            StressStop.NoTemperature => (Level.Unknown, L.T($"Stopped after {Elapsed(ran)}: the CPU temperature could no longer be read.", $"Berhenti setelah {Elapsed(ran)}: suhu CPU tidak lagi terbaca.")),
            StressStop.OnBattery => (Level.Unknown, L.T("Stopped: the PC went on battery.", "Berhenti: PC beralih ke baterai.")),
            StressStop.HardwareError => (Level.Bad, L.T($"Windows logged a hardware error during the test (after {Elapsed(ran)}). The CPU, RAM or their settings (overclock, EXPO/XMP) aren't stable. See the Event Log.", $"Windows mencatat error hardware selama tes (setelah {Elapsed(ran)}). CPU, RAM, atau pengaturannya (overclock, EXPO/XMP) tidak stabil. Lihat Event Log.")),
            _ => (Level.Bad, L.T($"A calculation came out wrong after {Elapsed(ran)}: the CPU or RAM isn't stable. Turn off any overclock or EXPO/XMP and test again.", $"Ada perhitungan yang salah setelah {Elapsed(ran)}: CPU atau RAM tidak stabil. Matikan overclock atau EXPO/XMP lalu tes lagi.")),
        };
        Log.Info($"Stress test ended: {why}, {Elapsed(ran)}, max {max}");
        Render();
    }

    // ---------------- Memory test ----------------

    void ReadMemoryResult()
    {
        _memRead = true;
        Task.Run(MemoryDiag.Last).ContinueWith(t => { _memResult = t.Result; if (_page is ToolsPage or MemoryPage) Render(); }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    void MemoryTestPage()
    {
        PageTitle.Text = ToolTitle(MemoryPage);
        if (!_memRead) ReadMemoryResult();
        var sp = new StackPanel();
        sp.Children.Add(Ui.T(L.T("Last result", "Hasil terakhir"), 13.5, Ui.Accent2, FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
        if (_memResult is { } m)
        {
            sp.Children.Add(Ui.Bullet(m.ErrorsFound ? Level.Bad : Level.Ok,
                m.ErrorsFound ? L.T($"{m.Time:dd MMM yyyy HH:mm}: errors were found in the RAM.", $"{m.Time:dd MMM yyyy HH:mm}: ditemukan error di RAM.")
                              : L.T($"{m.Time:dd MMM yyyy HH:mm}: no errors found.", $"{m.Time:dd MMM yyyy HH:mm}: tidak ada error."), 13.5));
            if (m.ErrorsFound)
                sp.Children.Add(Ui.T(L.T("Turn off EXPO/XMP in the BIOS and test again. If errors remain, test one RAM stick at a time to find the faulty one.", "Matikan EXPO/XMP di BIOS lalu tes lagi. Jika error masih ada, tes satu keping RAM bergantian untuk menemukan yang rusak."), 12.5, Ui.Muted, margin: new Thickness(0, 4, 0, 0)));
        }
        else sp.Children.Add(Ui.T(_memRead && Scanner.IsAdmin ? L.T("Windows hasn't run a memory test on this PC yet (or its result was cleared from the log).", "Windows belum pernah menjalankan tes memori di PC ini (atau hasilnya sudah terhapus dari log).")
                                  : L.T("Reading the result needs administrator rights.", "Membaca hasilnya butuh hak administrator."), 13, Ui.Muted));
        PageHost.Children.Add(Ui.Card(sp));

        var how = new StackPanel();
        how.Children.Add(Ui.T(L.T("Run the test", "Jalankan tes"), 13.5, Ui.Accent2, FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
        how.Children.Add(Ui.T(L.T("Windows Memory Diagnostic checks the RAM outside Windows, so nothing else is using it. Windows asks whether to restart now or at the next start. The test takes about 10–20 minutes; the PC then starts normally and the result appears here. It only reads and writes RAM: your files aren't touched, but save your work before restarting.",
                                  "Windows Memory Diagnostic memeriksa RAM di luar Windows, jadi tidak ada program lain yang memakainya. Windows akan bertanya mau restart sekarang atau saat menyala berikutnya. Tes butuh sekitar 10–20 menit; setelah itu PC menyala normal dan hasilnya muncul di sini. Tes hanya membaca dan menulis RAM: file kamu tidak disentuh, tapi simpan pekerjaanmu sebelum restart."),
                              13, Ui.Text));
        var open = new Button { Content = L.T("Open Windows Memory Diagnostic", "Buka Windows Memory Diagnostic"), Style = (Style)FindResource("PrimaryButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        open.Click += (_, _) => MemoryDiag.Open();
        how.Children.Add(open);
        PageHost.Children.Add(Ui.Card(how));
    }

    // ---------------- Report ----------------

    void SaveReport()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"{AppInfo.Name} report {DateTime.Now:yyyy-MM-dd HH-mm}.html",
            Filter = L.T("Web page (*.html)|*.html", "Halaman web (*.html)|*.html"),
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var summary = !_scanning && _results.Count > 0 ? Summary.Build(_results.Values) : null;
            string html = Report.Html(summary, _results.Values, _hardware,
                new Report.Extras(StorageCheck.Drives, _bench.Count > 0 ? _bench : null, _benchFor, _stressResult),
                DateTime.Now, Environment.UserName, Environment.MachineName);
            File.WriteAllText(dlg.FileName, html, new System.Text.UTF8Encoding(false));
            Process.Start("explorer.exe", $"/select,\"{dlg.FileName}\"");
        }
        catch (Exception e)
        {
            Log.Error("Save report", e);
            MessageBox.Show(this, L.T($"The report could not be saved: {e.Message}", $"Laporan gagal disimpan: {e.Message}"), AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

#if NOADMIN
    /// <summary>Screenshot tests: sample tool results and a sample SMART table (no admin rights in the test build).</summary>
    public void ShowToolSamplesForTest()
    {
        var d = new DriveReport { Number = 0, Model = "Sample SSD", Kind = "SSD SATA", Health = 94, HealthNote = L.T("Based on the wear the drive reports.", "Berdasarkan keausan yang dilaporkan drive."),
                                  Temperature = 38, PowerOnHours = 14_532, PowerCycles = 1_204, WrittenGB = 18_400, ReadGB = 25_100 };
        d.Smart.AddRange([new("01", "Raw Read Error Rate", 100, 100, 0, 0), new("05", "Reallocated Sectors Count", 100, 100, 10, 0),
                          new("09", "Power-On Hours", 100, 100, 0, 14_532), new("0C", "Power Cycle Count", 100, 100, 0, 1_204),
                          new("C5", "Current Pending Sector Count", 100, 100, 0, 0), new("C7", "UltraDMA CRC Error Count", 100, 100, 0, 0),
                          new("CA", "Percent Lifetime Used", 94, 94, 1, 6), new("F6", "Total Host Sector Writes", 100, 100, 0, 38_587_576_320)]);
        var day = DateTime.Today;
        d.History = [new(day.AddDays(-60), 95, 37, 17_800, 13_900), new(day, 94, 38, 18_400, 14_532)];
        d.Trend = DriveHealth.Trend(d.History);
        StorageCheck.UseForTest([d]);
        _bench.Clear();
        _bench.AddRange([new(DiskBench.Tests[0], 560.4, 510.2, 560, 510), new(DiskBench.Tests[1], 520.1, 480.9, 520, 480),
                         new(DiskBench.Tests[2], 380.7, 330.5, 92_900, 80_700), new(DiskBench.Tests[3], 38.2, 92.6, 9_300, 22_600)]);
        _benchFor = "C:";
        _stressTemps.AddRange(Enumerable.Range(0, 60).Select(i => 45f + 33f * (1 - MathF.Exp(-i / 12f))));
        _stressMax = _stressTemps.Max();
        (_stressLevel, _stressResult) = (Level.Ok, L.T("Stable: 1:00 at full load, highest 78 °C, no errors.", "Stabil: 1:00 beban penuh, tertinggi 78 °C, tanpa error."));
        Render();
    }
#endif

    // ---------------- Drive health (on each drive's page) ----------------

    UIElement? DriveCards(HwComponent hw)
    {
        if (!int.TryParse(hw.Key.AsSpan(4), out int n)) return null; // keys are "disk0", "disk1"…
        var d = StorageCheck.Drives.FirstOrDefault(x => x.Number == n);
        var sp = new StackPanel();
        if (d is null)
        {
            sp.Children.Add(Ui.Card(Ui.T(_scanning ? L.T("Reading SMART…", "Membaca SMART…")
                : Scanner.IsAdmin ? L.T("SMART data isn't available for this drive.", "Data SMART tidak tersedia untuk drive ini.")
                : L.T("SMART data (health, temperature, the attribute table) needs administrator rights.", "Data SMART (kesehatan, suhu, tabel atribut) butuh hak administrator."), 13, Ui.Muted)));
            return sp;
        }

        // Health: big score on the left, the key numbers on the right
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_gridCols >= 2 ? 200 : 150) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel();
        left.Children.Add(Ui.T(L.T("Health", "Kesehatan"), 12.5, Ui.Muted));
        var lv = d.Health is int h ? DriveHealth.LevelOf(h) : Level.Unknown;
        left.Children.Add(Ui.T(d.Health is int hp ? $"{hp} %" : "–", 34, lv == Level.Ok ? Ui.Text : Ui.Color(lv), FontWeights.SemiBold, wrap: false));
        left.Children.Add(Ui.T(d.HealthNote, 11.5, Ui.Muted, margin: new Thickness(0, 2, 14, 0)));
        g.Children.Add(left);
        var rows = new List<Row>();
        if (d.Temperature is int t) rows.Add(new(L.T("Temperature", "Suhu"), $"{t} °C", t >= 70 ? Level.Bad : t >= 60 ? Level.Warn : null));
        if (d.PowerOnHours > 0) rows.Add(new(L.T("Power-on time", "Jam pemakaian"), L.T($"{d.PowerOnHours:N0} h (~{d.PowerOnHours / 24.0 / 365:0.0} years)", $"{d.PowerOnHours:N0} jam (~{d.PowerOnHours / 24.0 / 365:0.0} tahun)")));
        if (d.PowerCycles > 0) rows.Add(new(L.T("Power cycles", "Dinyalakan"), $"{d.PowerCycles:N0}"));
        if (d.WrittenGB is ulong w) rows.Add(new(L.T("Total written", "Total ditulis"), Fmt.GiBytes(w)));
        if (d.ReadGB is ulong r) rows.Add(new(L.T("Total read", "Total dibaca"), Fmt.GiBytes(r)));
        if (d.Trend is { } tr)
        {
            if (tr.WrittenPerDayGB is double wd) rows.Add(new(L.T("Written per day", "Ditulis per hari"), $"{wd:0.#} GB"));
            rows.Add(new(L.T("Expected life", "Perkiraan umur"), tr.YearsLeft is double y
                ? L.T($"~{y:0.#} more years at your current use", $"~{y:0.#} tahun lagi dengan pemakaianmu sekarang")
                : L.T($"No measurable wear in {tr.Days:0} days", $"Belum ada keausan terukur dalam {tr.Days:0} hari")));
        }
        else
        {
            int days = d.History.Count == 0 ? 0 : (int)(d.History[^1].Date - d.History[0].Date).TotalDays;
            rows.Add(new(L.T("Expected life", "Perkiraan umur"), L.T($"Measuring: needs a week of history ({days} of 7 days so far). Nyanitor records one reading a day when it scans.",
                                                                      $"Sedang diukur: butuh riwayat satu minggu ({days} dari 7 hari). Nyanitor mencatat satu data per hari saat memindai."), Level.Unknown));
        }
        var right = RowsGrid(rows, 150);
        Grid.SetColumn(right, 1);
        g.Children.Add(right);
        var card = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var pill = Ui.Pill(lv);
        DockPanel.SetDock(pill, Dock.Right);
        head.Children.Add(pill);
        head.Children.Add(Ui.T(L.T("Drive health", "Kesehatan drive"), 13.5, Ui.Accent2, FontWeights.SemiBold));
        card.Children.Add(head);
        card.Children.Add(g);
        sp.Children.Add(Ui.Card(card));

        // The full SMART table
        if (d.Smart.Count > 0)
        {
            bool ata = d.Smart.Any(s => s.Current is not null);
            var tg = new Grid();
            double[] widths = ata ? [44, -1, 70, 70, 80, 130] : [44, -1, 150];
            foreach (var wd in widths) tg.ColumnDefinitions.Add(new ColumnDefinition { Width = wd < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(wd) });
            string[] heads = ata ? ["ID", L.T("Attribute", "Atribut"), L.T("Current", "Kini"), L.T("Worst", "Terburuk"), L.T("Threshold", "Batas"), "Raw"] : ["ID", L.T("Attribute", "Atribut"), L.T("Value", "Nilai")];
            int rowIx = 0;
            void AddRow(string[] cells, Brush fg, FontWeight weight, bool divider)
            {
                tg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                if (divider)
                {
                    var lineB = new Border { BorderBrush = Ui.Divider, BorderThickness = new Thickness(0, 1, 0, 0) };
                    Grid.SetRow(lineB, rowIx);
                    Grid.SetColumnSpan(lineB, widths.Length);
                    tg.Children.Add(lineB);
                }
                for (int c = 0; c < cells.Length; c++)
                {
                    var tb = Ui.T(cells[c], 12.5, fg, weight, new Thickness(0, 5, 10, 5), wrap: false);
                    tb.TextTrimming = TextTrimming.CharacterEllipsis;
                    if (c >= 2) tb.TextAlignment = TextAlignment.Right;
                    Grid.SetRow(tb, rowIx);
                    Grid.SetColumn(tb, c);
                    tg.Children.Add(tb);
                }
                rowIx++;
            }
            AddRow(heads, Ui.Muted, FontWeights.Normal, false);
            foreach (var s in d.Smart)
            {
                string[] cells = ata ? [s.Id, s.Name, s.Current?.ToString() ?? "–", s.Worst?.ToString() ?? "–", s.Threshold?.ToString() ?? "–", s.Raw.ToString("N0")] : [s.Id, s.Name, s.Raw.ToString("N0")];
                AddRow(cells, s.Level is Level l ? Ui.Color(l) : Ui.Text, s.Level is not null ? FontWeights.SemiBold : FontWeights.Normal, true);
            }
            var table = new StackPanel();
            table.Children.Add(Ui.T(L.T("SMART attributes", "Atribut SMART"), 13.5, Ui.Accent2, FontWeights.SemiBold, new Thickness(0, 0, 0, 2)));
            table.Children.Add(Ui.T(ata ? L.T("The drive's own self-monitoring. Current and Worst count down from 100 (or 200/253); a drive is failing when Current reaches the Threshold. Raw is the actual count.",
                                              "Pemantauan mandiri dari drive. Kini dan Terburuk menghitung turun dari 100 (atau 200/253); drive dianggap gagal saat Kini mencapai Batas. Raw adalah hitungan sebenarnya.")
                                        : L.T("The NVMe health log reported by the drive.", "Log kesehatan NVMe yang dilaporkan drive."),
                                    11.5, Ui.Muted, margin: new Thickness(0, 0, 0, 6)));
            table.Children.Add(tg);
            sp.Children.Add(Ui.Card(table));
        }
        return sp;
    }
}
