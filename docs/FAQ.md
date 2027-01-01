# Nyanitor FAQ

[Bahasa Indonesia](FAQ.id.md)

**Is it safe? Does it change anything on my PC?**
It only reads. It never installs or removes drivers, never changes the BIOS or Windows settings, and never deletes files. The only thing it writes is its own settings and history in `%LOCALAPPDATA%\Nyanitor`.

**Why does it ask for administrator rights?**
Windows only lets admin programs read the CPU sensor, SMART data from drives, and the crash dumps in `C:\Windows\Minidump`. Without admin, Nyanitor still runs; those parts just say "not readable".

**Why does Windows say "Windows protected your PC" when I install it?**
The installer is not digitally signed yet (a certificate costs money every year). Click **More info**, then **Run anyway**.

**What is PawnIO and do I need it?**
A free kernel driver by a third party that lets programs read the CPU temperature on modern PCs. You only need it for the CPU temperature. Nyanitor doesn't include it; the **Install PawnIO** button installs it from its official source.

**Does Nyanitor send my data anywhere?**
No data about you. It makes two requests: nvidia.com, with the GPU model (for example "GeForce RTX 4070"), to see whether your NVIDIA driver is the latest; and github.com, to see whether a newer Nyanitor exists. Turn the second off in Settings, or start with `--offline` to skip both.

**How do I update Nyanitor?**
When a new version is out, a bar with a **Download** button appears. Run the new MSI: it sees the installed version and offers **Update** (settings and history are kept) or **Remove**. Nyanitor never updates itself in the background: an unsigned program that downloads and installs itself with admin rights is exactly what antivirus programs distrust, and a half-finished update could break it.

**Is this as detailed as CPU-Z or HWiNFO?**
The **Hardware** page covers what most people open those for: CPU, board and BIOS, RAM modules per slot, GPU, drives, network and Windows, plus every sensor with min/max/average. Not there yet: RAM timings (CL) and SPD data, which need a kernel driver.

**Something went wrong. How do I report it?**
Open **Settings → Open log folder** and attach `nyanitor.log` to an issue on GitHub. It lists errors and checks that couldn't be read. Your Windows user name and PC name are left out of it.

**Why doesn't it update my drivers for me?**
On purpose. A wrong driver can make a PC unstable, and the right choice sometimes depends on things a program can't see. Nyanitor tells you when an update exists and links to the official page; you decide.

**My PC had several blue screens with different codes. What does that mean?**
When every crash has a different stop code and no common driver shows up, the cause is usually hardware that is a little unstable, most often RAM. Nyanitor checks whether your RAM runs above its rated speed (EXPO/XMP). If it does, try turning EXPO/XMP off in the BIOS for a week. If it already runs at stock speed, the next step is a memory test or Windows' Driver Verifier.

**A "virtual device" shows an error. Is my hardware broken?**
No. Virtual devices are made by software, for example a controller app's gamepad bus. At worst that program doesn't work right; reinstall it if you need it. That's why it is yellow, not red.

**What do the colors mean?**
Green ✓ healthy, yellow ! worth watching, red ✕ needs fixing, grey ? couldn't be read. Every color also has its own symbol, so you don't need to tell colors apart.

**Can I switch to a light theme?**
Settings → Theme, or the palette button at the top right. There are six; Classic is the light one, and Midnight (dark) is the default.

**Who is Nya?**
Janitor Nya is the cousin of Nya the NerdCat from NyaLauncy, a PSP launcher by the same author. She sweeps through your PC and her face tells you how it went.

**Where are my settings? How do I reset them?**
In `%LOCALAPPDATA%\Nyanitor`. Close Nyanitor and delete the folder to start fresh.
