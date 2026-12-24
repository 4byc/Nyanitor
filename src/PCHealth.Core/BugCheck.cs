namespace PCHealth.Core;

// BSOD stop codes: every official name (BugCheckNames), a plain meaning for the common ones,
// and a link to Microsoft's documentation. Used by the event log and the minidump reader.
public static class BugCheck
{
    /// <summary>Plain-language meaning of the stop codes home PCs actually hit.</summary>
    static Dictionary<uint, string> Meanings => new()
    {
        [0x0A]  = L.T("a driver accessed memory it shouldn't", "driver mengakses memori yang tidak boleh"),
        [0x19]  = L.T("damaged kernel memory pool, usually a driver", "pool memori kernel rusak, biasanya driver"),
        [0x1A]  = L.T("memory management problem, often RAM or EXPO/XMP", "masalah manajemen memori, sering RAM atau EXPO/XMP"),
        [0x1E]  = L.T("a kernel driver crashed", "driver kernel crash"),
        [0x24]  = L.T("NTFS file system or disk problem", "masalah file system NTFS atau disk"),
        [0x3B]  = L.T("error in the user→kernel transition, often a driver", "error saat transisi user→kernel, sering driver"),
        [0x4E]  = L.T("memory page list damaged, often RAM or a driver", "daftar halaman memori rusak, sering RAM atau driver"),
        [0x50]  = L.T("invalid memory access, driver or RAM", "akses memori invalid, driver atau RAM"),
        [0x7A]  = L.T("could not read data from the disk or pagefile", "gagal membaca data dari disk atau pagefile"),
        [0x7B]  = L.T("Windows can't reach the boot drive (storage driver, BIOS SATA mode)", "Windows tidak bisa mengakses drive boot (driver storage, mode SATA di BIOS)"),
        [0x7E]  = L.T("a system thread crashed, usually a driver", "thread sistem crash, biasanya driver"),
        [0x7F]  = L.T("CPU trap the kernel couldn't handle: hardware, overclock or driver", "trap CPU yang tidak tertangani: hardware, overclock, atau driver"),
        [0x8E]  = L.T("a kernel program crashed, often RAM or a driver", "program kernel crash, sering RAM atau driver"),
        [0x9C]  = L.T("the CPU reported a hardware error", "CPU melaporkan error hardware"),
        [0x9F]  = L.T("a driver failed during sleep or wake", "driver gagal saat sleep atau wake"),
        [0xA0]  = L.T("power management error (sleep/hibernate)", "error manajemen daya (sleep/hibernate)"),
        [0xBE]  = L.T("a driver wrote to read-only memory", "driver menulis ke memori read-only"),
        [0xC2]  = L.T("a driver used memory pool the wrong way", "driver memakai pool memori dengan salah"),
        [0xC4]  = L.T("Driver Verifier caught a faulty driver", "Driver Verifier menangkap driver yang bermasalah"),
        [0xC5]  = L.T("a driver damaged memory", "driver merusak memori"),
        [0xD1]  = L.T("a driver accessed memory it shouldn't", "driver mengakses memori yang tidak boleh"),
        [0xEA]  = L.T("a device driver (often the graphics driver) got stuck", "driver perangkat (sering driver grafis) macet"),
        [0xED]  = L.T("the boot volume couldn't be mounted: disk or file system problem", "volume boot gagal dibuka: masalah disk atau file system"),
        [0xEF]  = L.T("a critical Windows process died", "proses penting Windows mati"),
        [0xF4]  = L.T("a critical process ended, often a failing disk", "proses penting berhenti, sering disk bermasalah"),
        [0xF7]  = L.T("a driver wrote past the end of its stack buffer", "driver menulis melewati batas stack"),
        [0xFC]  = L.T("code tried to run from memory marked not runnable, usually a driver", "kode dijalankan dari memori yang tidak boleh dieksekusi, biasanya driver"),
        [0xFE]  = L.T("USB driver error", "error driver USB"),
        [0x101] = L.T("a CPU core stopped responding: overclock, voltage or BIOS", "satu core CPU berhenti merespons: overclock, voltase, atau BIOS"),
        [0x109] = L.T("kernel code or data was changed: driver or RAM", "kode atau data kernel berubah: driver atau RAM"),
        [0x10D] = L.T("a driver broke driver framework rules", "driver melanggar aturan framework driver"),
        [0x113] = L.T("the graphics kernel hit a fatal error", "kernel grafis mengalami error fatal"),
        [0x116] = L.T("the GPU did not recover after a driver reset", "GPU tidak pulih setelah reset driver"),
        [0x117] = L.T("the GPU stopped responding", "GPU berhenti merespons"),
        [0x119] = L.T("the graphics scheduler hit an error, usually the GPU driver", "penjadwal grafis error, biasanya driver GPU"),
        [0x124] = L.T("hardware error: CPU, RAM, PCIe or voltage", "error hardware: CPU, RAM, PCIe, atau voltase"),
        [0x12B] = L.T("a memory page was damaged by faulty hardware (RAM)", "halaman memori rusak karena hardware (RAM)"),
        [0x133] = L.T("a driver or storage device hung for too long", "driver atau storage macet terlalu lama"),
        [0x139] = L.T("corrupt kernel data structure, often a driver", "struktur data kernel rusak, sering driver"),
        [0x13A] = L.T("kernel memory heap damaged, usually a driver", "heap memori kernel rusak, biasanya driver"),
        [0x144] = L.T("USB 3 driver error", "error driver USB 3"),
        [0x154] = L.T("storage or memory store problem", "masalah storage atau memory store"),
        [0x1000007E] = L.T("a system thread crashed, usually a driver", "thread sistem crash, biasanya driver"),
        [0x1000008E] = L.T("a kernel program crashed, often RAM or a driver", "program kernel crash, sering RAM atau driver"),
        [0x100000EA] = L.T("a device driver (often the graphics driver) got stuck", "driver perangkat (sering driver grafis) macet"),
        [0xC000021A] = L.T("a core Windows process failed (Winlogon/CSRSS)", "proses inti Windows gagal (Winlogon/CSRSS)"),
    };

    public static string? Name(uint code) => BugCheckNames.All.GetValueOrDefault(code);

    public static string? Meaning(uint code) => Meanings.GetValueOrDefault(code);

    public static string Describe(uint code) => (Name(code), Meaning(code)) switch
    {
        (string n, string m) => $"0x{code:X} {n} — {m}",
        (string n, null) => $"0x{code:X} {n}",
        _ => L.T($"0x{code:X} (unknown code)", $"0x{code:X} (kode tidak dikenal)"),
    };

    public static string Short(uint code) => Name(code) is string n ? $"BSOD 0x{code:X} {n}" : $"BSOD 0x{code:X}";

    /// <summary>
    /// Microsoft's page for this stop code. Codes with a known meaning link straight to their page
    /// (bug-check-0x50--page-fault-in-nonpaged-area); the rest go to a search, which always finds something.
    /// The page names aren't fully regular, so the odd ones are listed (each link was checked to open).
    /// </summary>
    public static string DocsUrl(uint code)
    {
        const string Base = "https://learn.microsoft.com/windows-hardware/drivers/debugger/";
        if (Name(code) is string n && Meanings.ContainsKey(code) && code != 0xC000021A)
        {
            string dash = code switch
            {
                0xFC or 0x101 or 0x109 or 0x10D or 0x113 or 0x116 or 0x117 or 0x119 or 0x124 or 0x12B => "---",
                0x133 => "-",
                _ => "--",
            };
            return $"{Base}bug-check-0x{code:x}{dash}{n.ToLowerInvariant().Replace('_', '-')}";
        }
        string terms = Uri.EscapeDataString(Name(code) is string name ? $"bug check 0x{code:X} {name}" : $"bug check 0x{code:X}");
        return $"https://learn.microsoft.com/search/?terms={terms}";
    }
}
