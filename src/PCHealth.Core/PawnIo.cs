using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace PCHealth.Core;

/// <summary>
/// The PawnIO driver, needed for the CPU temperature. Not bundled because there is no written permission to
/// redistribute its installer, so it is installed from its official source through winget.
/// </summary>
public static class PawnIo
{
    public const string Website = "https://pawnio.eu/";

    public static bool IsInstalled
    {
        get
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
                if (key is not null) return true;
            }
            return false;
        }
    }

    /// <summary>Only called after the user presses the button. False = winget isn't available.</summary>
    public static async Task<bool> InstallAsync()
    {
        try
        {
            // The winget window is shown on purpose so the user sees what happens
            using var p = Process.Start(new ProcessStartInfo("winget",
                "install --id namazso.PawnIO --exact --source winget --accept-source-agreements") { UseShellExecute = true });
            if (p is null) return false;
            await p.WaitForExitAsync();
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
