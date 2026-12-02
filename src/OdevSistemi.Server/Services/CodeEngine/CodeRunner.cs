using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>Derleme sonucu. Başarısızsa Output'ta gcc'nin hata mesajları vardır.</summary>
public record CompileResult(bool Success, string Output, string? ExePath);

/// <summary>Bir çalıştırmanın sonucu ve ölçümleri.</summary>
public record RunResult(
    int ExitCode,
    string Stdout,
    string Stderr,
    bool TimedOut,          // süre sınırı aşıldı (ör. sonsuz döngü)
    bool MemoryExceeded,    // bellek sınırına ulaşıldı
    bool OutputTruncated,   // çıktı çok uzundu, bir kısmı kesildi
    double ElapsedMs,       // duvar saati süresi
    double CpuMs,           // programın gerçekten kullandığı işlemci süresi (CPU döngü sayacından, hassas)
    long PeakMemoryBytes,   // en yüksek AYRILMIŞ bellek (bellek sınırı kontrolü için)
    long PeakWorkingSetBytes) // programın gerçekten DOKUNDUĞU en yüksek bellek (karmaşıklık için)
{
    /// <summary>Program zaman/bellek sınırına takılmadan hata koduyla kapandı (ör. sıfıra bölme, segfault).</summary>
    public bool Crashed => !TimedOut && !MemoryExceeded && ExitCode != 0;
}

/// <summary>
/// Final İster 2 (derleme) ve İster 3'ün (çalıştırma) temeli.
/// Öğrencinin C kodunu gcc ile derler ve programı zaman + bellek sınırıyla, güvenlik kutusu içinde çalıştırır.
///
/// Kullanım:
///   using var slot = await runner.AcquireSlotAsync();      // aynı anda en fazla N değerlendirme
///   using var ws = new CodeWorkspace();                     // geçici klasör
///   var c = await runner.CompileAsync(kod, ws);
///   if (c.Success) { var r = await runner.RunAsync(c.ExePath!, "5"); }
/// </summary>
public sealed class CodeRunner
{
    private readonly CodeRunnerOptions _options;
    private readonly ILogger<CodeRunner> _logger;
    private readonly SemaphoreSlim _gate;

    public CodeRunner(CodeRunnerOptions options, ILogger<CodeRunner> logger)
    {
        _options = options;
        _logger = logger;
        _gate = new SemaphoreSlim(Math.Max(1, options.MaxParallelJobs));
    }

    public CodeRunnerOptions Options => _options;

    /// <summary>
    /// Değerlendirme sırası. Sınav biterken 40 öğrenci aynı anda gönderirse
    /// hepsi aynı anda derlenip çalışırsa ölçümler bozulur ve sunucu yavaşlar.
    /// Bu yüzden aynı anda en fazla MaxParallelJobs değerlendirme yapılır, diğerleri sırada bekler.
    /// </summary>
    public async Task<IDisposable> AcquireSlotAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        return new SlotReleaser(_gate);
    }

    // =====================================================================
    // DERLEME
    // =====================================================================
    public async Task<CompileResult> CompileAsync(string code, CodeWorkspace workspace, CancellationToken ct = default)
    {
        string exeName = OperatingSystem.IsWindows() ? "prog.exe" : "prog";
        string exePath = Path.Combine(workspace.Dir, exeName);
        await File.WriteAllTextAsync(Path.Combine(workspace.Dir, "main.c"), code ?? "", new UTF8Encoding(false), ct);

        var psi = new ProcessStartInfo(_options.GccPath)
        {
            WorkingDirectory = workspace.Dir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        // -O0   : optimizasyon KAPALI. Açık olursa gcc bazı döngüleri tek formüle çevirebilir
        //         (ör. 1..n toplamı) ve ölçülen karmaşıklık öğrencinin yazdığı algoritmayı yansıtmaz.
        // -static: program MSYS2 kütüphanelerine ihtiyaç duymadan tek başına çalışsın.
        // -lm   : math.h fonksiyonları (sqrt, pow...) için.
                foreach (string arg in new[] { "main.c", "-o", exeName, "-std=c11", "-O0", "-Wall" })
            psi.ArgumentList.Add(arg);
        if (OperatingSystem.IsWindows())
            psi.ArgumentList.Add("-static");   // macOS'taki derleyici -static desteklemiyor
        psi.ArgumentList.Add("-lm");

        using var process = new Process { StartInfo = psi };
        try
        {
            process.Start();
        }
        catch (Win32Exception)
        {
            _logger.LogError("gcc bulunamadı: {Path}", _options.GccPath);
            return new CompileResult(false,
                $"Sunucuda C derleyicisi bulunamadı ({_options.GccPath}). Eğitmen bilgisayarında gcc kurulu olmalı.", null);
        }

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        Task<string> stderrTask = process.StandardError.ReadToEndAsync(ct);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_options.CompileTimeoutMs);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            return new CompileResult(false, "Derleme zaman aşımına uğradı.", null);
        }

        string output = (await stdoutTask + await stderrTask)
            .Replace(workspace.Dir + Path.DirectorySeparatorChar, "")   // hata mesajlarında sunucunun klasör yolu görünmesin
            .Trim();
        if (output.Length > 8000)
            output = output[..8000] + "\n...";

        bool success = process.ExitCode == 0 && File.Exists(exePath);
        return new CompileResult(success, output, success ? exePath : null);
    }

    // =====================================================================
    // ÇALIŞTIRMA
    // =====================================================================
    /// <param name="input">Programa klavyeden (stdin) verilecek girdi.</param>
    /// <param name="timeoutMs">Boş bırakılırsa ayarlardaki RunTimeoutMs kullanılır.</param>
    public async Task<RunResult> RunAsync(string exePath, string input, int? timeoutMs = null, CancellationToken ct = default)
    {
        int limitMs = timeoutMs ?? _options.RunTimeoutMs;
        long memoryLimit = (long)_options.MemoryLimitMb * 1024 * 1024;
        int maxOutputChars = _options.MaxOutputKb * 1024;

        var psi = new ProcessStartInfo(exePath)
        {
            WorkingDirectory = Path.GetDirectoryName(exePath)!,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false),   // başa görünmez BOM karakteri eklenmesin
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var process = new Process { StartInfo = psi };
        WindowsJob? job = OperatingSystem.IsWindows() ? WindowsJob.Create(memoryLimit) : null;
        try
        {
            var stopwatch = Stopwatch.StartNew();
            process.Start();
            if (job is not null && OperatingSystem.IsWindows())
            {
                try
                {
                    job.Attach(process);
                }
                catch
                {
                    TryKill(process);   // kutuya alınamayan program korumasız çalışmasın
                    throw;
                }
            }

            // Çıktıları okumaya HEMEN başla: okunmazsa program yazarken takılır.
            Task<(string Text, bool Truncated)> stdoutTask = ReadLimitedAsync(process.StandardOutput, maxOutputChars);
            Task<(string Text, bool Truncated)> stderrTask = ReadLimitedAsync(process.StandardError, 4000);
            // Girdiyi ayrı bir görevde yaz: program girdiyi hiç okumazsa yazma işlemi bizi bekletmesin.
            Task stdinTask = WriteInputAsync(process, input);

            // Windows dışı sistemlerde bellek, çalışma sırasında aralıklarla örneklenir.
            long sampledPeak = 0;
            using var samplerStop = new CancellationTokenSource();
            Task sampler = job is null ? SamplePeakMemoryAsync(process, v => sampledPeak = v, samplerStop.Token) : Task.CompletedTask;

            bool timedOut = false;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(limitMs);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                timedOut = true;
                if (job is not null && OperatingSystem.IsWindows()) job.Kill();
                TryKill(process);
                process.WaitForExit(3000);
            }
            stopwatch.Stop();
            samplerStop.Cancel();

            try { await stdinTask; } catch { /* program girdiyi okumadan kapandıysa önemli değil */ }
            try { await sampler; } catch { }
            var (stdout, truncated) = await stdoutTask;
            var (stderr, _) = await stderrTask;

            double cpuMs = stopwatch.Elapsed.TotalMilliseconds;
            long peak = sampledPeak;
            long workingSet = sampledPeak;
            if (job is not null && OperatingSystem.IsWindows())
            {
                (cpuMs, peak) = job.GetStats();   // ~15,6 ms adımlı süre + ayrılmış bellek
                // Hassas ölçümler: varsa döngü sayacından süre ve çalışma kümesi kullanılır.
                cpuMs = WindowsProcessStats.CpuMsFromCycles(process) ?? cpuMs;
                workingSet = WindowsProcessStats.PeakWorkingSet(process) ?? peak;
            }

            int exitCode = timedOut ? -1 : process.ExitCode;
            bool memoryExceeded = !timedOut && peak >= memoryLimit * 0.95;

            return new RunResult(exitCode, stdout, stderr, timedOut, memoryExceeded, truncated,
                stopwatch.Elapsed.TotalMilliseconds, cpuMs, peak, workingSet);
        }
        finally
        {
            if (job is not null && OperatingSystem.IsWindows())
                job.Dispose();
        }
    }

    // =====================================================================
    // Yardımcılar
    // =====================================================================
    private static async Task WriteInputAsync(Process process, string input)
    {
        try
        {
            string text = input ?? "";
            if (!text.EndsWith('\n')) text += "\n";   // scanf son satırı rahat okusun
            await process.StandardInput.WriteAsync(text);
            await process.StandardInput.FlushAsync();
        }
        catch (IOException) { /* program girdiyi okumadan kapandı */ }
        catch (InvalidOperationException) { }
        finally
        {
            try { process.StandardInput.Close(); } catch { }   // "girdi bitti" (EOF) sinyali
        }
    }

    /// <summary>Çıktıyı sonuna kadar okur ama sadece ilk maxChars karakteri saklar.</summary>
    private static async Task<(string Text, bool Truncated)> ReadLimitedAsync(StreamReader reader, int maxChars)
    {
        var sb = new StringBuilder();
        var buffer = new char[4096];
        bool truncated = false;
        int read;
        while ((read = await reader.ReadAsync(buffer, 0, buffer.Length)) > 0)
        {
            int room = maxChars - sb.Length;
            if (room > 0)
                sb.Append(buffer, 0, Math.Min(read, room));
            if (read > room)
                truncated = true;   // fazlası okunup atılır, böylece program yazarken takılmaz
        }
        return (sb.ToString(), truncated);
    }

    private static async Task SamplePeakMemoryAsync(Process process, Action<long> report, CancellationToken ct)
    {
        long peak = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                process.Refresh();
                if (process.HasExited) break;
                peak = Math.Max(peak, process.PeakWorkingSet64);
                report(peak);
                await Task.Delay(5, ct);
            }
            catch { break; }
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch { }
    }

    private sealed class SlotReleaser : IDisposable
    {
        private SemaphoreSlim? _gate;
        public SlotReleaser(SemaphoreSlim gate) => _gate = gate;
        public void Dispose()
        {
            _gate?.Release();
            _gate = null;   // iki kez bırakılmasın
        }
    }
}
