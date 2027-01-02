# Credits

## Libraries bundled in Nyanitor.exe

| Component | Used for | License |
|---|---|---|
| [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6 | CPU, GPU and drive sensors | MPL-2.0, unmodified |
| [DiskInfoToolkit](https://github.com/Blacktempel/DiskInfoToolkit) 1.1.2 | SMART data | MPL-2.0, unmodified |
| [RAMSPDToolkit-NDD](https://github.com/Blacktempel/RAMSPDToolkit) 1.4.2 | Dependency of the above | MPL-2.0, unmodified |
| [BlackSharp.Core](https://github.com/Blacktempel/BlackSharp) 1.0.7 | Dependency of the above | MPL-2.0, unmodified |
| [HidSharp](https://software.seekye.com/hidsharp) 2.6.4 | Dependency of LibreHardwareMonitorLib | Apache-2.0 |
| [Mono.Posix.NETStandard](https://github.com/mono/mono) 1.0.0 | Dependency of LibreHardwareMonitorLib | MIT |
| [.NET](https://github.com/dotnet/dotnet) 10, WPF, System.Management | Runtime, UI, WMI | MIT |

The full license texts are in the app under **About & licenses** (`src/PCHealth.App/about/licenses.txt`).

## Not bundled

- [PawnIO](https://pawnio.eu/): the kernel driver that lets the CPU sensor be read. Installed separately, from its official source, only when you press the button in the app.

## Build tools

- [WiX Toolset](https://wixtoolset.org/) 5 for the MSI installer.
- [xUnit](https://xunit.net/) for tests.

## Ideas and look

- **Nya** and the dark purple and pink look come from [NyaLauncy](https://github.com/4byc/NyaLauncy) by the same author, where Nya the NerdCat lives on a PSP Go. Janitor Nya is her cousin.
- The status-first Overview follows what good status pages and dashboards do: one clear answer first, then what to do, then the details.
- Driver lookups use NVIDIA's public driver search on nvidia.com.

Nyanitor was built with help from an AI coding assistant (Claude by Anthropic), and designed, directed and tested by Maykel Murpi Walidan the First (byc).

## Linux version

The Linux version (`src/Nyanitor.Linux`) contains none of the Windows libraries above. It uses [Avalonia](https://github.com/AvaloniaUI/Avalonia) 12.2.2 (MIT), SkiaSharp and HarfBuzzSharp (MIT; Skia is BSD), Tmds.DBus.Protocol and MicroCom (MIT), the [Inter](https://github.com/rsms/inter) font (SIL OFL 1.1) and .NET 10 (MIT). The AppImage starts with the [AppImage runtime](https://github.com/AppImage/type2-runtime) (MIT, with libfuse under LGPL 2.1). Every text: `nyanitor --licenses`.
