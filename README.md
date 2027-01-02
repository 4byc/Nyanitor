<p align="center"><img src="docs/screenshots/icon.png" width="96" alt="Janitor Nya"></p>

<p align="center"><a href="#install">Install</a> · <a href="#if-something-goes-wrong">Troubleshooting</a> · <a href="docs/FAQ.md">FAQ</a> · <a href="docs/FAQ.id.md">FAQ (Bahasa Indonesia)</a></p>

# Nyanitor

A small PC health checker for Windows. Temperatures, disk health, the Windows event log, drivers and blue screens are all checked in one place, and you get a plain answer: is my PC fine, and if not, what should I do first? Janitor Nya, cousin of Nya the NerdCat from [NyaLauncy](https://github.com/4byc/NyaLauncy), sweeps through your PC and tells you what she found.

<p align="center"><img src="docs/screenshots/windows-overview.png" width="49%" alt="Overview: Nya with the verdict, temperatures, RAM, storage, logs, network and what to do first"> <img src="docs/screenshots/windows-charts.png" width="49%" alt="Live charts: temperature, load, clock, power, memory, fans, disk and network"></p>

- **One answer first.** Nya with the verdict, live tiles around her, then the 3 things worth doing
- **Know your PC, like CPU-Z and HWiNFO.** A box for every part (CPU, motherboard, RAM, GPU, each drive, network, Windows); open one for the full specs and every sensor with now / min / max / average
- **Live charts** for CPU and GPU temperature, load and clocks, with 1, 5 or 30 minutes of history
- **Blue screen detective.** Reads crash dumps, names the driver on the stack, and spots the "different code every time" pattern that usually means unstable RAM
- **Driver check, never driver install.** Compares your NVIDIA driver with the latest one and links to the official AMD and Realtek pages
- **Disk health** from SMART, with history so a growing error count stands out
- Six themes: **Midnight** (the default), Black, Ember, Ocean, Matcha, and **Classic** (light)
- English and Bahasa Indonesia
- Read-only: never installs drivers, never touches the BIOS, never deletes anything

> Tested on Windows 11 with an AMD Ryzen desktop and an NVIDIA GPU. Other PCs should work. Sensors the PC doesn't expose show as "not readable" instead of guessing.

## Features

**Overview.** Nya's mood follows the result: happy when everything is fine, worried for yellow, panicking for red, unsure when she can't see everything. Around her is a dashboard: live tiles for CPU and GPU temperature, RAM, storage health, the logs and the network, each opening its page, then the few things worth doing.

**Hardware.** One tree, like HWiNFO: the motherboard on top, with the CPU, GPU, RAM, Storage (each drive under it), network and Windows below. Every row shows the key specs, live numbers and a small live chart; click a row for that part's full page. The sidebar shows the same tree while you are in Hardware. The CPU page also shows the temperature check, and the Storage page the SMART health of every drive. Open a part for a CPU-Z style table (cores, cache, socket, BIOS, RAM modules per slot with part number, VRAM, driver, display mode, drive type and firmware, network link speed, Windows build) and an HWiNFO style sensor table: every temperature, clock, load, power, voltage and fan the PC exposes, with now, min, max and average since the app opened. **Copy all** puts it on the clipboard as plain text for a forum post. Serial numbers, MAC addresses and the PC name are never read.

**Logs.** What Windows wrote down: the event log, blue screens (BSOD) and driver problems, each with its own page.

**Live charts.** Every chart side by side (temperatures, load, clocks, power, memory, fans, disk and network), one reading per second, sized to the window so on a normal screen there is nothing to scroll. Click a chart to see it large with now, min, average and max. The charts keep running while a scan is in progress.

**Temperature.** CPU, GPU and drive temperatures against safe limits. The CPU needs PawnIO (see [CPU temperature](#cpu-temperature)).

**Storage.** SMART data for every drive: health, wear, reallocated sectors, CRC errors. Counters are remembered between scans, so "still 5151 CRC errors" and "rising" are told apart. Each drive's page shows a **health score** (the wear the drive reports, minus points for error counters, so a drive with unreadable sectors never looks healthy), temperature, power-on time, data written and read, and the **full SMART attribute table** (ID, current, worst, threshold, raw). Nyanitor keeps one reading per drive per day, and after a week it shows how much you write per day and, for SSDs, the expected life left at that rate. Drives are stored under a hash, so their serial numbers are never written to disk.

**Event Log.** Dangerous Windows events (unexpected restarts, disk and WHEA hardware errors) from the last 7, 30 or 100 days.

**Drivers.** Devices with problems, old driver versions left behind, drivers for devices no longer connected, and the update check. Virtual devices made by software (for example a controller app's gamepad bus) are marked yellow, not red: the hardware is fine.

**BSOD.** Every minidump in C:\Windows\Minidump: stop code, its meaning, and the non-Microsoft driver on the stack. Every official stop code is named (over 300), the common ones are explained in plain words, and each crash links to Microsoft's page for its code. Across several dumps it looks for a common driver, or for the varying-codes pattern that points at RAM, and checks whether the RAM runs above its rated speed (EXPO/XMP).

**Tools.** Tests you start yourself; each one says what it does before it runs.
- **Drive speed:** sequential and random read/write (SEQ 1M Q8/Q1, RND 4K Q32/Q1) on the drive you pick, with Windows' cache off. It uses a 1 GB temporary file that is deleted when the test ends (even if Nyanitor is closed), and writes at most about 5 GB in total, a tiny part of an SSD's rated endurance. It won't start if the drive would be left with less than 2 GB or 5% free.
- **CPU stress test:** 1, 3 or 5 minutes of full load on every core with ordinary math (no AVX "power virus"), checking every answer. It stops by itself at 90 °C, when Windows logs a hardware (WHEA) error, when an answer comes out wrong, when the temperature can't be read for 3 seconds, or when a laptop goes on battery. It needs admin rights and a readable CPU temperature, and never runs without one.
- **Memory test:** opens Windows Memory Diagnostic (Windows' own RAM test, run at the next restart) and shows its last result.
- **Save a report:** one HTML file with the verdict, suggestions, hardware, SMART tables, test results and every check, for a forum post or a technician. No serial numbers, MAC addresses, user name or PC name; no scripts; nothing is uploaded.

Settings (language, theme, update check), the error-counter and drive history, and the log are saved in `%LOCALAPPDATA%\Nyanitor`.

**Log.** `nyanitor.log` records when Nyanitor starts and closes, errors, and checks that couldn't be read, with the reason. It stays under about 1 MB (older lines move to `nyanitor.old.log`) and leaves out your Windows user name and PC name. **Settings → Open log folder** shows it; attach it when you report a bug.

## Install

No PC skills needed.

1. Download `Nyanitor-Setup.msi` from the [Releases](https://github.com/4byc/Nyanitor/releases/latest) page.
2. Double-click the MSI. If Windows shows "Windows protected your PC", click **More info**, then **Run anyway**. The installer is not digitally signed yet; that is the only reason for the warning.
3. Accept the license, click **Install**, then **Finish**. Leave "Open Nyanitor now" ticked to start it right away.
4. Say **Yes** when Windows asks for administrator rights. Without them, CPU temperature, SMART and crash dumps can't be read.

The app is one self-contained exe: .NET is inside, nothing else to install.

**Portable instead?** Download `Nyanitor-portable.zip`, unzip it anywhere and run `Nyanitor.exe` (keep the files in the folder together). No installer, no Start Menu entry; settings still go to `%LOCALAPPDATA%\Nyanitor`.

### CPU temperature

Reading the CPU sensor needs [PawnIO](https://pawnio.eu/), a free kernel driver by a third party. Nyanitor does not include it. The yellow bar in the app has an **Install PawnIO** button that installs it from its official source with winget. Everything else works without it.

### Update or remove

- Update: when a new version is out, Nyanitor shows a bar with a **Download** button (it asks GitHub when it starts; turn that off in Settings). Run the new MSI: it sees the installed version and asks **Update** or **Remove**. Your settings and history are kept. Nyanitor never downloads or installs anything by itself.
- Remove: run the MSI and choose **Remove**, or Settings → Apps → Installed apps → Nyanitor → Uninstall (portable: delete the folder). To also remove settings, delete `%LOCALAPPDATA%\Nyanitor`.

## If something goes wrong

- **Many categories say "not readable".** Nyanitor is running without admin rights. Click **Run as admin** in the yellow bar.
- **CPU temperature is n/a.** PawnIO is missing or the app is not running as admin.
- **The NVIDIA check says it can't reach nvidia.com.** The rest of the scan is unaffected. Start with `--offline` to skip the check.

More questions? See the [FAQ](docs/FAQ.md) ([Bahasa Indonesia](docs/FAQ.id.md)).

## Releasing

See [docs/RELEASING.md](docs/RELEASING.md).

## Build

Needs the .NET 10 SDK on Windows.

```powershell
# App (needs admin to run)
dotnet build src\PCHealth.App

# Release: Nyanitor.exe (.NET inside) and its native DLLs in dist\app
dotnet publish src\PCHealth.App -c Release -o dist\app

# Installer + portable zip: dist\Nyanitor-Setup.msi, dist\Nyanitor-portable.zip (run after publish)
dotnet build installer -c Release

# Icon and installer pictures, made from assets\icon.txt
dotnet run --project tools\MakeArt -- assets\icon.txt assets\nyanitor.ico installer\art
```

There is also a console version: `dotnet run --project src\PCHealth.Cli -- --lang id` (add `--hardware` for the spec list only).

Options for both: `--lang en|id`, `--days 30` (event log range), `--dump-dir <folder>`, `--offline`. The app also takes `--theme <name>` (Midnight, Black, Ember, Ocean, Matcha, Classic) and `--screenshot <folder>` (scan, save every page as PNG, exit; used for visual testing). A build that runs without admin, for testing: `dotnet build src\PCHealth.App -p:NoAdmin=true`.

## Tests

The checks, the summary logic, settings and Nya's moods live in `src/PCHealth.Core` and are tested without any UI:

```powershell
dotnet test tests\PCHealth.Tests
```

## Robustness

- **Read-only.** The scan only reads. The only things written are Nyanitor's own files in `%LOCALAPPDATA%\Nyanitor`.
- **Tolerant settings.** A missing or damaged `settings.json` falls back to defaults; an unknown theme becomes Midnight; older files without a theme still load.
- **Sensors that fail are said to fail.** Every value that can't be read shows as "not readable" with the reason, never as a made-up number.
- **One check failing doesn't stop the scan.** Each check runs on its own; an error becomes that category's "not readable".

## Project layout

```
src/
  PCHealth.Core/    checks (temperature, storage, event log, drivers, BSOD), summary,
                    live monitor, settings, Nya's moods and pixel art reader
  PCHealth.App/     WPF app: sidebar, pages, charts, themes (Theme.cs), NyaView
  PCHealth.Cli/     console version
tests/              xUnit tests for Core, the themes and the tile layout
assets/             nya.txt (Janitor Nya, 16x16), icon.txt and the icon made from it
tools/MakeArt/      makes the .ico and installer pictures from icon.txt
installer/          WiX MSI: Package.wxs, license, pictures, README.txt (+ BACA-DULU.txt in Indonesian)
docs/               UI conventions, FAQ, releasing
```

| File | Purpose |
|---|---|
| `src/PCHealth.App/Theme.cs` | Every color, for all themes (see [docs/UI.md](docs/UI.md)) |
| `src/PCHealth.App/OverviewPage.cs` | The status-first Overview page with Nya |
| `src/PCHealth.App/Tiles.cs` | Overview tiles, gauges and the turning shapes |
| `src/PCHealth.App/Motion.cs` | All movement; off when Windows animation effects are off |
| `src/PCHealth.App/LiveChart.cs` | The live chart control |
| `src/PCHealth.Core/MinidumpCheck.cs` | Crash dump reading and the cross-dump patterns |
| `src/PCHealth.Core/DriverUpdates.cs` | NVIDIA version check and vendor links |
| `src/PCHealth.Core/Nya.cs` | Nya's moods, comments and pixel art reader |
| `src/PCHealth.Core/HardwareInfo.cs` | CPU-Z style specs from WMI and the registry |
| `src/PCHealth.Core/SensorStats.cs` | Now / min / max / average per sensor |
| `src/PCHealth.Core/UpdateCheck.cs` | Latest-release check on GitHub |
| `src/PCHealth.Core/Log.cs` | nyanitor.log: errors and unreadable checks, size-capped |
| `src/PCHealth.App/HardwarePage.cs` | Hardware boxes and detail pages |
| `src/PCHealth.Core/DriveHealth.cs` | Drive health score, daily drive history and wear trend |
| `src/PCHealth.Core/DiskBench.cs` | Drive speed test (unbuffered, temporary file) |
| `src/PCHealth.Core/StressTest.cs` | CPU stress load and its safety rules (StressGuard) |
| `src/PCHealth.Core/MemoryDiag.cs` | Opens Windows Memory Diagnostic, reads its result |
| `src/PCHealth.Core/Report.cs` | The HTML report (no serials, user or PC name) |
| `src/PCHealth.Core/BugCheck.cs` | Stop code names, meanings and Microsoft links |
| `src/PCHealth.App/MainWindow.Tools.cs` | Tools pages and the drive health cards |
| `src/PCHealth.App/PCHealth.App.csproj` | The version number (one place; the MSI and About read it) |

## Safety

- Nyanitor never installs or removes drivers and never changes BIOS or Windows settings. Driver updates are only checked and linked.
- Two network calls, neither with data about you: the NVIDIA driver lookup on nvidia.com (sends the GPU model) and the update check on github.com (a plain request for the latest release; off in Settings). `--offline` turns both off.
- The PawnIO button runs `winget install` for PawnIO only when you click it.
- Links the app opens are checked first: update links must point to github.com, driver links to nvidia.com.
- Nyanitor runs as admin, so its .NET DLLs sit next to the exe (in Program Files when installed, where only an admin can change them) instead of being unpacked to the user's TEMP folder at every start.
- The log file leaves out your Windows user name and PC name; hardware specs leave out serial numbers and MAC addresses.
- The speed test and the stress test only run when you start them and confirm. The speed test writes one temporary file that Windows deletes when the test ends. The stress test stops itself at 90 °C, on any hardware or calculation error, when the temperature can't be read, or on battery; your CPU also protects itself (it throttles at its own limit, around 95–100 °C). Save your work first: an unstable PC can crash under load.
- The memory test is Windows' own (mdsched.exe); Nyanitor only opens it, and Windows asks before restarting.
- Results are hints, not a diagnosis. Back up important data before changing drivers or hardware.

## Linux (early test)

<p align="center"><img src="docs/screenshots/linux-overview.png" width="49%" alt="Overview on Linux: temperatures, RAM, storage, logs, network and what to do first"> <img src="docs/screenshots/linux-hardware.png" width="49%" alt="Hardware on Linux: a card for every part of the PC"></p>

The pictures show a made-up PC.

The Linux version shows the overview, hardware, storage, temperatures and logs in one AppImage. It only reads, and has not been tried on many real PCs yet. Its only internet connection is the update check, a plain request to github.com that you can turn off in Settings. Drive health needs smartmontools. Its code is in `src/Nyanitor.Linux`; `packaging/linux/build-appimage.sh` packs it.

## Legal

Nyanitor is released under the MIT License; see [LICENSE](LICENSE). It bundles third-party libraries under their own licenses (LibreHardwareMonitorLib and friends under MPL-2.0, .NET under MIT); see [CREDITS.md](CREDITS.md) and **About & licenses** in the app. PawnIO is not included.

"NVIDIA", "GeForce", "AMD", "Realtek" and "Windows" are trademarks of their owners. Nyanitor is not affiliated with any of them.

Nyanitor was built with help from an AI coding assistant (Claude by Anthropic). It was designed, directed and tested on a real PC by its author, Maykel Murpi Walidan the First (byc).

## Credits

Nyanitor reads the hardware through LibreHardwareMonitor and Blacktempel's DiskInfoToolkit, and takes its cat and its look from NyaLauncy. See [CREDITS.md](CREDITS.md) for exactly what comes from where.
