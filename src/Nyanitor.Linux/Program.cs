using System.Globalization;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using PCHealth.Core;

namespace Nyanitor.Linux;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--version")) { Console.WriteLine($"{AppInfo.Name} {AppInfo.Version}"); return 0; }
        if (args.Contains("--licenses")) { using var s = typeof(Program).Assembly.GetManifestResourceStream("licenses-full.txt")!; Console.Write(new StreamReader(s).ReadToEnd()); return 0; }
        L.Load(Option(args, "--lang"));
        if (args.Contains("--text")) return PrintText();
        Motion.Allowed = !args.Contains("--still");
        if (args.Length > 0 && !args.Contains("--lang") && Motion.Allowed)
        {
            Console.WriteLine("nyanitor            open the window\nnyanitor --text     print the results here\nnyanitor --lang id  Bahasa Indonesia\nnyanitor --still    open the window without moving parts, for slow PCs\nnyanitor --licenses  every license in full\nnyanitor --version");
            return args[0] is "-h" or "--help" ? 0 : 2;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Crash", e.ExceptionObject as Exception ?? new Exception("unknown"));
        Log.Info($"{AppInfo.Name} {AppInfo.Version} for Linux started · {Environment.OSVersion.Version} · language {L.Code} · theme {Prefs.Current.Theme}");
        try { return BuildAvaloniaApp().StartWithClassicDesktopLifetime([]); }
        catch (Exception e)
        {
            // No screen (ssh, a server) is the usual reason: say what still works
            Log.Error("Window", e);
            Console.Error.WriteLine($"The window can't be opened: {e.Message}\nTry: nyanitor --text");
            return 1;
        }
    }

    static string? Option(string[] args, string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();

    /// <summary>The same answer in the terminal, e.g. for a bug report.</summary>
    static int PrintText()
    {
        foreach (var h in LinuxHardware.Read()) Console.WriteLine($"{h.Title,-12} {h.Headline}  {string.Join(", ", h.Summary)}");
        Console.WriteLine();
        var results = new List<CheckResult>();
        foreach (var r in Scanner.RunAll(null))
        {
            results.Add(r);
            Console.WriteLine($"[{LevelText.Label(r.Level)}] {Scanner.Title(r.Name)}: {r.Verdict}");
            foreach (var n in r.Notices) Console.WriteLine($"    {n}");
            foreach (var f in r.Findings) Console.WriteLine($"  - {f.Text}");
        }
        var s = Summary.Build(results);
        Console.WriteLine($"\n{s.Title}. {s.Detail}");
        foreach (var a in s.Actions) Console.WriteLine($"  * {a.Category}: {a.Text}");
        return s.Level == Level.Bad ? 1 : 0;
    }
}

public sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(Tap.FocusStyle());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Look.Apply(Prefs.Current.Theme);
        RequestedThemeVariant = Look.P.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => Log.Info("Closed");
            window.Start();
            _ = window.CheckUpdateAsync();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
