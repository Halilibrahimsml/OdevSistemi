using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>
/// Karmaşıklık ölçümü için HASSAS ölçümler (program kapandıktan sonra, süreç tanıtıcısı hâlâ açıkken okunur).
///
/// Neden gerekli?
///  - Windows'un normal işlemci süresi sayacı ~15,6 ms'lik adımlarla artar (0, 15.6, 31.2 ...).
///    Kısa çalışan programlarda bu, büyüme eğilimini bozar. CPU DÖNGÜ SAYACI (QueryProcessCycleTime)
///    ise işlemcinin gerçekten harcadığı döngüleri sayar; adım sorunu yoktur.
///  - "Ayrılmış bellek" (commit) ölçüsü küçük malloc'ları her zaman yansıtmaz.
///    ÇALIŞMA KÜMESİ (peak working set) ise programın gerçekten DOKUNDUĞU belleği gösterir.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsProcessStats
{
    /// <summary>1 ms'de kaç CPU döngüsü sayıldığı. Sunucu ilk ölçümde bir kez kendi üzerinde kalibre edilir.</summary>
    private static readonly Lazy<double> CyclesPerMs = new(Calibrate);

    /// <summary>Programın kullandığı işlemci süresi (ms, döngü sayacından). Okunamazsa null.</summary>
    public static double? CpuMsFromCycles(Process process)
    {
        try
        {
            if (!QueryProcessCycleTime(process.Handle, out ulong cycles) || cycles == 0)
                return null;
            double perMs = CyclesPerMs.Value;
            return perMs > 0 ? cycles / perMs : null;
        }
        catch { return null; }
    }

    /// <summary>Programın en yüksek çalışma kümesi (bayt). Okunamazsa null.</summary>
    public static long? PeakWorkingSet(Process process)
    {
        try
        {
            var counters = new PROCESS_MEMORY_COUNTERS { cb = (uint)Marshal.SizeOf<PROCESS_MEMORY_COUNTERS>() };
            return K32GetProcessMemoryInfo(process.Handle, ref counters, counters.cb)
                ? (long)(ulong)counters.PeakWorkingSetSize
                : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Sunucunun kendi iş parçacığını ~50 ms meşgul edip "ms başına döngü" oranını ölçer (3 deneme, en büyüğü).
    /// Oran biraz hatalı olsa bile karmaşıklık sonucu değişmez: bütün ölçümler aynı oranla çarpılır,
    /// büyüme eğilimi (oranlar) aynı kalır.
    /// </summary>
    private static double Calibrate()
    {
        double best = 0;
        IntPtr thread = GetCurrentThread();
        for (int i = 0; i < 3; i++)
        {
            if (!QueryThreadCycleTime(thread, out ulong c0)) return 0;
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalMilliseconds < 50) { }   // bilerek boş döngü
            if (!QueryThreadCycleTime(thread, out ulong c1)) return 0;
            best = Math.Max(best, (c1 - c0) / sw.Elapsed.TotalMilliseconds);
        }
        return best;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_MEMORY_COUNTERS
    {
        public uint cb;
        public uint PageFaultCount;
        public UIntPtr PeakWorkingSetSize;
        public UIntPtr WorkingSetSize;
        public UIntPtr QuotaPeakPagedPoolUsage;
        public UIntPtr QuotaPagedPoolUsage;
        public UIntPtr QuotaPeakNonPagedPoolUsage;
        public UIntPtr QuotaNonPagedPoolUsage;
        public UIntPtr PagefileUsage;
        public UIntPtr PeakPagefileUsage;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryProcessCycleTime(IntPtr processHandle, out ulong cycleTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryThreadCycleTime(IntPtr threadHandle, out ulong cycleTime);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool K32GetProcessMemoryInfo(IntPtr process, ref PROCESS_MEMORY_COUNTERS counters, uint cb);
}
