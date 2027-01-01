Nyanitor - PC health checker for Windows
made by Maykel Murpi Walidan the First (byc)
https://github.com/4byc/Nyanitor
=================================================
(Bahasa Indonesia: see BACA-DULU.txt)

Install (Nyanitor-Setup.msi)
1. Double-click Nyanitor-Setup.msi.
2. If a blue "Windows protected your PC" screen appears, click "More info", then "Run anyway".
   It appears because the installer isn't digitally signed yet, not because of a virus.
3. Follow the installer: accept the license, click Install, then Finish.
   Leave "Open Nyanitor now" checked to start it right away.
4. Click "Yes" when Windows asks for admin rights (also when opening it from the Start Menu).
   Without admin, the CPU temperature, SSD health (SMART) and BSOD data can't be read.

Portable (Nyanitor-portable.zip)
- Unzip anywhere and run Nyanitor.exe. Nothing to install.
  Keep the files in the folder together: Nyanitor.exe needs the DLLs next to it.
  Put the folder somewhere only you can change (not a shared folder), because Nyanitor runs as admin.
- Settings are still saved in %LOCALAPPDATA%\Nyanitor.

Look
- The default theme is the dark "Midnight". Settings > Theme has six; "Classic" is the light one.
- English by default; Bahasa Indonesia in Settings > Language.

CPU temperature
- Needs PawnIO, a free driver by a third party (pawnio.eu). It is not included here.
- The app has an "Install PawnIO" button that installs it from its official source.
  Without PawnIO every other check still works.

What the app does
- It only READS: temperatures, SSDs, event log, drivers, BSOD records.
- It never installs drivers, never changes BIOS settings, never sends personal data.
  It uses the internet for two things only: the latest NVIDIA driver version on nvidia.com
  (sends only the GPU model) and the latest Nyanitor version on GitHub (can be turned off in Settings).

Updates
- When a new version is out, Nyanitor shows a "new version available" bar with a Download button.
- Run the new Nyanitor-Setup.msi. It sees the version you have and asks: Update or Remove.
  Update keeps your settings and history.

Remove
- Run Nyanitor-Setup.msi and choose Remove, or Settings > Apps > Installed apps > Nyanitor > Uninstall.
- Portable: just delete the folder.
