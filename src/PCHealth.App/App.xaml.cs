using System.IO;
using System.Windows;
using PCHealth.Core;

namespace PCHealth.App;

public partial class App : Application
{
    // Options:
    //   --days 30                initial event log range
    //   --lang en|id             language for this session only
    //   --dump-dir <path>        another minidump folder
    //   --offline                no online checks (NVIDIA driver version, Nyanitor updates)
    //   --theme <name>           theme for this session only: Midnight, Black, Ember, Ocean, Matcha, Classic
    //   --screenshot <folder>    scan, save pictures of every page to the folder, then exit (for testing)
    protected override void OnExit(ExitEventArgs e)
    {
        SensorHub.Close();
        if (_logging) Log.Info("Closed");
        base.OnExit(e);
    }

    bool _logging;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) =>
        {
            if (e.Args.Contains("--screenshot")) return;
            Log.Error("Unexpected error", ex.Exception);
            MessageBox.Show(L.T($"Something went wrong:\n{ex.Exception.Message}", $"Terjadi error:\n{ex.Exception.Message}"), AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };
        var args = e.Args;
        string? Arg(string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        L.Load(Arg("--lang"));
        Theme.Apply(Arg("--theme") ?? Prefs.Current.Theme);
        var options = new ScanOptions(
            Days: int.TryParse(Arg("--days"), out var d) && d > 0 ? d : 7,
            DumpDir: Arg("--dump-dir"),
            Online: !args.Contains("--offline"));
        string? shotDir = Arg("--screenshot");

        // Opened again while running → bring the existing window forward, no second window (screenshot mode excluded)
        if (shotDir is null && !SingleInstance.Claim())
        {
            Shutdown(0);
            return;
        }

        if (shotDir is null)
        {
            // Screenshot runs (testing) stay out of the user's log
            _logging = true;
            AppDomain.CurrentDomain.UnhandledException += (_, ex) => { if (ex.ExceptionObject is Exception x) Log.Error("Crash", x); };
            TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Error("Background task", ex.Exception); ex.SetObserved(); };
            Log.Info($"{AppInfo.Name} {AppInfo.Version} started · Windows {Environment.OSVersion.Version} · admin {(Scanner.IsAdmin ? "yes" : "no")} · PawnIO {(PawnIo.IsInstalled ? "yes" : "no")} · language {L.Code} · theme {Theme.Name}");
        }
        else
        {
            Log.Dir = Path.Combine(Path.GetTempPath(), "nyanitor-screenshot-log");
            Motion.Allowed = false;
        }

        var window = new MainWindow(options, autoScan: shotDir is null);
        MainWindow = window;

        if (shotDir is null)
        {
            SingleInstance.ListenFor(window);
            window.Show();
            return;
        }

        try
        {
            Directory.CreateDirectory(shotDir);
            // Mimic real clicks and redraws: WPF runs them with the Windows default format, not the app's choice
            System.Globalization.CultureInfo.CurrentCulture = new(L.Code == "id" ? "en-US" : "id-ID");
            await window.ScanAsync();
            await window.MonitorLoopAsync(20);
            void Shot(string name, int w, int h) => window.RenderTo(Path.Combine(shotDir, name + ".png"), w, h);
            Shot("1-overview", 1164, 841);
            Shot("2-wide", 1904, 1000);
            Shot("3-narrow", 640, 700);
            foreach (var page in new[] { "Hardware", "hw:cpu", "hw:memory", "hw:gpu", "hw:board", "hw:os", "hw:network", "hw:disk0", "hw:disk1", "Tools", "tool:speed", "tool:stress", "tool:memory", "Checks", "Live", "chart:Temperature", "Temperature", "Storage", "Drivers", "Event Log", "BSOD", "Advice", "Settings" })
            {
                window.OpenForTest(page);
                if (page == "Live") window.HoverForTest();
                Shot("page-" + page.Replace(' ', '-').Replace(':', '-'), 1164, 841);
            }
#if NOADMIN
            window.ShowToolSamplesForTest();
            foreach (var page in new[] { "hw:disk0", "tool:speed", "tool:stress", "Tools" })
            {
                window.OpenForTest(page);
                Shot("sample-" + page.Replace(":", "-"), 1164, 841);
            }
            Shot("sample-narrow", 640, 700);
#endif
            window.OpenForTest("Live");
            Shot("live-narrow", 640, 700);
            window.OpenForTest("Hardware");
            Shot("hardware-narrow", 640, 700);
            Shot("hardware-wide", 1904, 1000);
            window.ShowUpdateForTest();
            window.OpenForTest("Overview");
            Shot("update-bar", 1164, 841);
            // Switch language while running, without saving the choice
            window.OpenForTest("BSOD");
            await window.SetLanguageAsync("id", save: false);
            Shot("id-BSOD", 1164, 841);
            window.OpenForTest("Overview");
            Shot("id-overview", 1164, 841);
            window.OpenForTest("Settings");
            Shot("id-Settings", 1164, 841);
            // Switch theme while running, without saving the choice
            window.SetTheme(Theme.Name == "Classic" ? "Midnight" : "Classic", save: false);
            Shot("theme-Settings", 1164, 841);
            foreach (var page in new[] { "Overview", "Hardware", "hw:cpu", "hw:disk0", "Live", "chart:Temperature", "Drivers", "tool:stress", "tool:speed" })
            {
                window.OpenForTest(page);
                if (page == "Live") window.HoverForTest();
                Shot("theme-" + page.Replace(':', '-'), 1164, 841);
            }
            window.OpenForTest("Overview");
            foreach (string name in Prefs.Themes)
            {
                window.SetTheme(name, save: false);
                if (Theme.Name != name) throw new InvalidOperationException("No colors for theme " + name);
                Shot("overview-" + name, 1164, 841);
            }
            Shutdown(0);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(shotDir, "error.txt"), ex.ToString());
            Shutdown(1);
        }
    }
}
