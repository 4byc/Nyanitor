using System.Buffers;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PCHealth.Core;

/// <summary>One speed test: sequential or random, block size, how many requests are in flight.</summary>
public record BenchTest(string Name, bool Sequential, int BlockSize, int QueueDepth);

/// <summary>Speed in MB/s (1 MB = 1,000,000 bytes, as drive makers count) and operations per second.</summary>
public record BenchResult(BenchTest Test, double ReadMBps, double WriteMBps, double ReadIops, double WriteIops);

/// <summary>
/// Drive speed test. It writes one temporary file (deleted when the test ends, even if the app is killed)
/// with Windows' cache turned off, so it measures the drive and not RAM. To limit SSD wear each write test
/// stops after writing the file size once: a 1 GB test writes at most about 5 GB in total.
/// </summary>
public static class DiskBench
{
    public const string FileName = "nyanitor-speedtest.tmp";
    const FileOptions NoBuffering = (FileOptions)0x20000000; // FILE_FLAG_NO_BUFFERING
    const int Align = 4096;

    public static readonly BenchTest[] Tests =
    [
        new("SEQ 1M Q8", true, 1 << 20, 8),
        new("SEQ 1M Q1", true, 1 << 20, 1),
        new("RND 4K Q32", false, 4096, 32),
        new("RND 4K Q1", false, 4096, 1),
    ];

    /// <summary>Where the test file goes on a drive: the temp folder on the Windows drive, the root elsewhere.</summary>
    public static string FolderFor(string driveRoot)
    {
        string temp = Path.GetTempPath();
        return string.Equals(Path.GetPathRoot(temp), driveRoot, StringComparison.OrdinalIgnoreCase) ? temp : driveRoot;
    }

    /// <summary>Enough room for the file plus a safety margin (5% of the drive, at least 2 GB)?</summary>
    public static bool HasRoom(long free, long total, long fileSize) =>
        free - fileSize >= Math.Max(2L << 30, total / 20);

    /// <param name="progress">Called with the test about to run ("prepare" first), then each result.</param>
    public static async Task<List<BenchResult>> RunAsync(string folder, long fileSize, TimeSpan perTest,
        Action<string>? progress = null, Action<BenchResult>? result = null, CancellationToken ct = default)
    {
        fileSize = Math.Max(1 << 20, fileSize / (1 << 20) * (1 << 20)); // whole MBs, so every block fits
        string path = Path.Combine(folder, FileName);
        using var file = File.OpenHandle(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None,
            FileOptions.Asynchronous | FileOptions.WriteThrough | FileOptions.DeleteOnClose | NoBuffering, fileSize);

        progress?.Invoke("prepare");
        await FillAsync(file, fileSize, ct);

        var results = new List<BenchResult>();
        foreach (var t in Tests)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Invoke(t.Name);
            var (rBytes, rOps, rTime) = await PhaseAsync(file, fileSize, t, write: false, perTest, ct);
            var (wBytes, wOps, wTime) = await PhaseAsync(file, fileSize, t, write: true, perTest, ct);
            var r = new BenchResult(t, rBytes / 1e6 / rTime, wBytes / 1e6 / wTime, rOps / rTime, wOps / wTime);
            results.Add(r);
            result?.Invoke(r);
        }
        return results;
    }

    /// <summary>Write the whole file once with random bytes (compressing drives can't cheat on them).</summary>
    static async Task FillAsync(SafeFileHandle file, long size, CancellationToken ct)
    {
        using var buf = new AlignedBuffer((int)Math.Min(1 << 20, size));
        Random.Shared.NextBytes(buf.Memory.Span);
        for (long off = 0; off < size; off += buf.Length)
        {
            ct.ThrowIfCancellationRequested();
            int n = (int)Math.Min(buf.Length, size - off);
            await RandomAccess.WriteAsync(file, buf.Memory[..n], off, ct);
        }
    }

    static async Task<(long Bytes, long Ops, double Seconds)> PhaseAsync(SafeFileHandle file, long size, BenchTest t, bool write, TimeSpan duration, CancellationToken ct)
    {
        long blocks = size / t.BlockSize;
        long next = -1, bytes = 0, ops = 0;
        // Writes stop after one pass over the file (less SSD wear); reads run for the whole duration
        long writeLimit = blocks;
        var sw = Stopwatch.StartNew();

        async Task Worker()
        {
            using var buf = new AlignedBuffer(t.BlockSize);
            Random.Shared.NextBytes(buf.Memory.Span);
            var rnd = new Random();
            while (sw.Elapsed < duration && !ct.IsCancellationRequested)
            {
                long i = Interlocked.Increment(ref next);
                if (write && i >= writeLimit) break;
                long block = t.Sequential ? i % blocks : rnd.NextInt64(blocks);
                long off = block * t.BlockSize;
                if (write) await RandomAccess.WriteAsync(file, buf.Memory, off, ct);
                else await RandomAccess.ReadAsync(file, buf.Memory, off, ct);
                Interlocked.Add(ref bytes, t.BlockSize);
                Interlocked.Increment(ref ops);
            }
        }

        await Task.WhenAll(Enumerable.Range(0, t.QueueDepth).Select(_ => Task.Run(Worker, ct)));
        ct.ThrowIfCancellationRequested();
        return (bytes, ops, Math.Max(sw.Elapsed.TotalSeconds, 0.001));
    }

    /// <summary>Memory aligned to 4 KB, as unbuffered file access requires.</summary>
    sealed unsafe class AlignedBuffer : MemoryManager<byte>
    {
        readonly byte* _p;
        public int Length { get; }
        public AlignedBuffer(int length) { Length = length; _p = (byte*)NativeMemory.AlignedAlloc((nuint)length, Align); }
        public override Span<byte> GetSpan() => new(_p, Length);
        public override MemoryHandle Pin(int elementIndex = 0) => new(_p + elementIndex);
        public override void Unpin() { }
        protected override void Dispose(bool disposing) => NativeMemory.AlignedFree(_p);
    }
}
