namespace PCHealth.Core;

// BSOD stop code names and short meanings. Used by the event log and the minidump reader.
public static class BugCheck
{
    static Dictionary<uint, (string Name, string Meaning)> Codes => new()
    {
        [0x0A]  = ("IRQL_NOT_LESS_OR_EQUAL",             L.T("a driver accessed memory it shouldn't", "driver mengakses memori yang tidak boleh")),
        [0x1A]  = ("MEMORY_MANAGEMENT",                  L.T("memory management problem, often RAM/EXPO", "masalah manajemen memori — sering RAM/EXPO")),
        [0x1E]  = ("KMODE_EXCEPTION_NOT_HANDLED",        L.T("a kernel driver crashed", "driver kernel crash")),
        [0x24]  = ("NTFS_FILE_SYSTEM",                   L.T("NTFS file system or disk problem", "masalah file system NTFS / disk")),
        [0x3B]  = ("SYSTEM_SERVICE_EXCEPTION",           L.T("error in the user→kernel transition, often a driver", "error saat transisi user→kernel, sering driver")),
        [0x50]  = ("PAGE_FAULT_IN_NONPAGED_AREA",        L.T("invalid memory access, driver or RAM", "akses memori invalid — driver atau RAM")),
        [0x7A]  = ("KERNEL_DATA_INPAGE_ERROR",           L.T("could not read data from the disk/pagefile", "gagal membaca data dari disk/pagefile")),
        [0x7E]  = ("SYSTEM_THREAD_EXCEPTION_NOT_HANDLED",L.T("a system thread crashed, usually a driver", "thread sistem crash, biasanya driver")),
        [0x9F]  = ("DRIVER_POWER_STATE_FAILURE",         L.T("a driver failed during sleep/wake", "driver gagal saat sleep/wake")),
        [0xD1]  = ("DRIVER_IRQL_NOT_LESS_OR_EQUAL",      L.T("a driver accessed memory it shouldn't", "driver mengakses memori yang tidak boleh")),
        [0xEF]  = ("CRITICAL_PROCESS_DIED",              L.T("a critical Windows process died", "proses penting Windows mati")),
        [0xF7]  = ("DRIVER_OVERRAN_STACK_BUFFER",        L.T("a driver wrote past the end of its stack buffer", "driver menulis melewati batas stack")),
        [0x116] = ("VIDEO_TDR_FAILURE",                  L.T("the GPU did not recover after a driver reset", "GPU tidak pulih setelah reset driver")),
        [0x117] = ("VIDEO_TDR_TIMEOUT_DETECTED",         L.T("the GPU stopped responding", "GPU berhenti merespons")),
        [0x124] = ("WHEA_UNCORRECTABLE_ERROR",           L.T("hardware error: CPU/RAM/PCIe/voltage", "error hardware — CPU/RAM/PCIe/voltase")),
        [0x133] = ("DPC_WATCHDOG_VIOLATION",             L.T("a driver or storage device hung for too long", "driver/storage macet terlalu lama")),
        [0x139] = ("KERNEL_SECURITY_CHECK_FAILURE",      L.T("corrupt kernel data structure, often a driver", "struktur data kernel rusak, sering driver")),
        [0x154] = ("UNEXPECTED_STORE_EXCEPTION",         L.T("storage/memory store problem", "masalah storage/memory store")),
    };

    public static string Describe(uint code) =>
        Codes.TryGetValue(code, out var c) ? $"0x{code:X} {c.Name} — {c.Meaning}" : L.T($"0x{code:X} (unknown code)", $"0x{code:X} (kode tidak dikenal)");

    public static string Short(uint code) =>
        Codes.TryGetValue(code, out var c) ? $"BSOD 0x{code:X} {c.Name}" : $"BSOD 0x{code:X}";
}
