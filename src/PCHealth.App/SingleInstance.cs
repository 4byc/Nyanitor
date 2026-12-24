using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PCHealth.App;

/// <summary>
/// Only one Nyanitor per Windows session. The first one holds a named mutex and waits for a signal;
/// later ones signal "show your window" and exit, so there is never a second window or scan.
/// </summary>
static class SingleInstance
{
#if NOADMIN
    // The test build runs next to an installed Nyanitor instead of handing over to it
    const string MutexName = @"Local\Nyanitor-Test-SingleInstance", ShowName = @"Local\Nyanitor-Test-Show";
#else
    const string MutexName = @"Local\Nyanitor-SingleInstance", ShowName = @"Local\Nyanitor-Show";
#endif
    static Mutex? _mutex;
    static EventWaitHandle? _show;

    /// <summary>True if this is the first one. False: the first one has been signaled; just exit.</summary>
    public static bool Claim()
    {
        _mutex = new Mutex(true, MutexName, out bool first);
        _show ??= new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
        if (first) return true;

        AllowSetForegroundWindow(-1); // ASFW_ANY: allow the first one to come to the front
        _show.Set();
        return false;
    }

    /// <summary>Give up being the one instance (before starting an admin copy). The show listener keeps running.</summary>
    public static void Release()
    {
        if (_mutex is null) return;
        _mutex.ReleaseMutex();
        _mutex.Dispose();
        _mutex = null;
    }

    /// <summary>Wait for signals from later instances on a background thread; show the window on the UI thread.</summary>
    public static void ListenFor(Window window)
    {
        var show = _show!;
        var thread = new Thread(() =>
        {
            while (show.WaitOne())
                window.Dispatcher.BeginInvoke(() => BringToFront(window));
        }) { IsBackground = true, Name = "Nyanitor single instance" };
        thread.Start();
    }

    static void BringToFront(Window w)
    {
        if (!w.IsVisible) w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
        // Activate alone sometimes only flashes the taskbar; the Topmost trick forces the window to the front
        w.Topmost = true;
        w.Topmost = false;
        SetForegroundWindow(new WindowInteropHelper(w).Handle);
        w.Focus();
    }

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
}
