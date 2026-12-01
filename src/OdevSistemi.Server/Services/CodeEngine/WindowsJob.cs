using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>
/// Windows "Job Object": öğrenci programını bir kutunun içine koyar.
///  - Bellek sınırı: program sınırdan fazla bellek ayıramaz.
///  - Tek süreç: program başka program başlatamaz (ör. system("del ...") ya da fork bombası).
///  - Çökme penceresi yok: program çökerse Windows "program çalışmayı durdurdu" penceresi açmaz, hemen kapanır.
///  - Kutu kapanınca içindeki her şey öldürülür (iz kalmaz).
/// Ayrıca programın kullandığı İŞLEMCİ SÜRESİNİ ve EN YÜKSEK BELLEĞİNİ ölçmemizi sağlar.
/// Bu iki ölçüm, karmaşıklık analizinin temelidir.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsJob : IDisposable
{
    private IntPtr _handle;

    private WindowsJob(IntPtr handle) => _handle = handle;

    public static WindowsJob Create(long memoryLimitBytes)
    {
        IntPtr handle = CreateJobObject(IntPtr.Zero, null);
        if (handle == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Job Object oluşturulamadı.");

        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        info.BasicLimitInformation.LimitFlags =
            JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE |
            JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION |
            JOB_OBJECT_LIMIT_ACTIVE_PROCESS |
            JOB_OBJECT_LIMIT_PROCESS_MEMORY;
        info.BasicLimitInformation.ActiveProcessLimit = 1;
        info.ProcessMemoryLimit = (UIntPtr)(ulong)memoryLimitBytes;

        int length = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        IntPtr ptr = Marshal.AllocHGlobal(length);
        try
        {
            Marshal.StructureToPtr(info, ptr, false);
            if (!SetInformationJobObject(handle, JobObjectExtendedLimitInformation, ptr, (uint)length))
            {
                int err = Marshal.GetLastWin32Error();
                CloseHandle(handle);
                throw new Win32Exception(err, "Job Object sınırları ayarlanamadı.");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }

        return new WindowsJob(handle);
    }

    public void Attach(Process process)
    {
        if (!AssignProcessToJobObject(_handle, process.Handle))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Program güvenlik kutusuna alınamadı.");
    }

    /// <summary>İşlemci süresi (ms, kullanıcı + çekirdek) ve en yüksek bellek kullanımı (bayt).</summary>
    public (double CpuMs, long PeakMemoryBytes) GetStats()
    {
        double cpuMs = 0;
        long peak = 0;

        int accLen = Marshal.SizeOf<JOBOBJECT_BASIC_ACCOUNTING_INFORMATION>();
        IntPtr accPtr = Marshal.AllocHGlobal(accLen);
        try
        {
            if (QueryInformationJobObject(_handle, JobObjectBasicAccountingInformation, accPtr, (uint)accLen, IntPtr.Zero))
            {
                var acc = Marshal.PtrToStructure<JOBOBJECT_BASIC_ACCOUNTING_INFORMATION>(accPtr);
                cpuMs = (acc.TotalUserTime + acc.TotalKernelTime) / 10_000.0;   // 100 ns birimi -> ms
            }
        }
        finally { Marshal.FreeHGlobal(accPtr); }

        int extLen = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        IntPtr extPtr = Marshal.AllocHGlobal(extLen);
        try
        {
            if (QueryInformationJobObject(_handle, JobObjectExtendedLimitInformation, extPtr, (uint)extLen, IntPtr.Zero))
            {
                var ext = Marshal.PtrToStructure<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>(extPtr);
                peak = (long)(ulong)ext.PeakProcessMemoryUsed;
            }
        }
        finally { Marshal.FreeHGlobal(extPtr); }

        return (cpuMs, peak);
    }

    /// <summary>Kutudaki her şeyi hemen öldürür (zaman aşımında kullanılır).</summary>
    public void Kill() => TerminateJobObject(_handle, 1);

    public void Dispose()
    {
        if (_handle != IntPtr.Zero)
        {
            CloseHandle(_handle);   // KILL_ON_JOB_CLOSE: içeride kalan varsa ölür
            _handle = IntPtr.Zero;
        }
    }

    // ------------------------------------------------------------------
    // Windows API tanımları (kernel32.dll)
    // ------------------------------------------------------------------
    private const int JobObjectBasicAccountingInformation = 1;
    private const int JobObjectExtendedLimitInformation = 9;

    private const uint JOB_OBJECT_LIMIT_ACTIVE_PROCESS = 0x00000008;
    private const uint JOB_OBJECT_LIMIT_PROCESS_MEMORY = 0x00000100;
    private const uint JOB_OBJECT_LIMIT_DIE_ON_UNHANDLED_EXCEPTION = 0x00000400;
    private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_ACCOUNTING_INFORMATION
    {
        public long TotalUserTime;
        public long TotalKernelTime;
        public long ThisPeriodTotalUserTime;
        public long ThisPeriodTotalKernelTime;
        public uint TotalPageFaultCount;
        public uint TotalProcesses;
        public uint ActiveProcesses;
        public uint TotalTerminatedProcesses;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, IntPtr lpInfo, uint cbInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryInformationJobObject(IntPtr hJob, int infoClass, IntPtr lpInfo, uint cbInfoLength, IntPtr lpReturnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateJobObject(IntPtr hJob, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
}
