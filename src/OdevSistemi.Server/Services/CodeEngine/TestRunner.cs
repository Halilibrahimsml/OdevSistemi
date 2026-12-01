using OdevSistemi.Server.Entities;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>Bir test senaryosu (veritabanındaki TestCase'in motor tarafındaki karşılığı).</summary>
public record TestInput(int OrderNo, string Input, string ExpectedOutput, bool IsSample)
{
    public static TestInput From(TestCase tc) => new(tc.OrderNo, tc.Input, tc.ExpectedOutput, tc.IsSample);
}

/// <summary>
/// Final İster 3: kodu test senaryolarıyla çalıştırıp her testin sonucunu bulur.
/// Derleme ve çalıştırma işini CodeRunner yapar; bu sınıf testleri sırayla çalıştırıp sonuçları değerlendirir.
/// </summary>
public sealed class TestRunner
{
    private readonly CodeRunner _runner;

    public TestRunner(CodeRunner runner) => _runner = runner;

    /// <summary>Kodu derler ve tüm testleri çalıştırır. Değerlendirme sırası (slot) burada alınır.</summary>
    public async Task<CodeRunReportDto> CompileAndTestAsync(string code, IEnumerable<TestInput> tests, CancellationToken ct = default)
    {
        List<TestInput> list = tests.OrderBy(t => t.OrderNo).ToList();

        using var slot = await _runner.AcquireSlotAsync(ct);
        using var workspace = new CodeWorkspace();

        CompileResult compile = await _runner.CompileAsync(code, workspace, ct);
        if (!compile.Success)
        {
            return new CodeRunReportDto
            {
                Compiled = false,
                CompileOutput = compile.Output,
                PassedTests = 0,
                TotalTests = list.Count
            };
        }

        List<TestCaseResultDto> results = await RunTestsAsync(compile.ExePath!, list, ct);
        return new CodeRunReportDto
        {
            Compiled = true,
            CompileOutput = compile.Output,
            PassedTests = results.Count(r => r.Passed),
            TotalTests = results.Count,
            Tests = results
        };
    }

    /// <summary>Derlenmiş programı her testle ayrı ayrı çalıştırır.</summary>
    public async Task<List<TestCaseResultDto>> RunTestsAsync(string exePath, IEnumerable<TestInput> tests, CancellationToken ct = default)
    {
        var results = new List<TestCaseResultDto>();

        foreach (TestInput test in tests.OrderBy(t => t.OrderNo))
        {
            RunResult run = await _runner.RunAsync(exePath, test.Input, ct: ct);
            (TestStatus status, string message) = Evaluate(run, test.ExpectedOutput, _runner.Options.RunTimeoutMs);

            results.Add(new TestCaseResultDto
            {
                OrderNo = test.OrderNo,
                IsSample = test.IsSample,
                Status = status,
                Message = message,
                Input = test.Input,
                ExpectedOutput = test.ExpectedOutput,
                ActualOutput = run.Stdout,
                CpuMs = Math.Round(run.CpuMs, 1)
            });
        }

        return results;
    }

    /// <summary>
    /// Öğrenciye gönderilecek rapordan gizli testlerin girdi/çıktılarını çıkarır.
    /// Öğrenci gizli testlerin sadece geçip geçmediğini görür; içeriğini görürse
    /// koda "if (n == 100) printf(5050)" gibi kopya yazabilir.
    /// </summary>
    public static CodeRunReportDto HideHiddenTests(CodeRunReportDto report)
    {
        foreach (TestCaseResultDto t in report.Tests.Where(t => !t.IsSample))
        {
            t.Input = null;
            t.ExpectedOutput = null;
            t.ActualOutput = null;
        }
        return report;
    }

    /// <summary>Çalıştırma sonucuna ve çıktıya bakarak testin durumunu belirler.</summary>
    public static (TestStatus Status, string Message) Evaluate(RunResult run, string expectedOutput, int timeoutMs)
    {
        if (run.TimedOut)
            return (TestStatus.TimeLimitExceeded, $"Süre aşıldı ({timeoutMs / 1000.0:0.#} sn). Sonsuz döngü olabilir.");

        if (run.MemoryExceeded)
            return (TestStatus.MemoryLimitExceeded, "Bellek sınırı aşıldı.");

        if (run.Crashed)
            return (TestStatus.RuntimeError, CrashMessage(run.ExitCode));

        return OutputComparer.AreEqual(run.Stdout, expectedOutput)
            ? (TestStatus.Passed, "Geçti")
            : (TestStatus.WrongAnswer, "Yanlış çıktı");
    }

    /// <summary>Windows'un çökme kodlarını öğrencinin anlayacağı mesaja çevirir.</summary>
    private static string CrashMessage(int exitCode) => unchecked((uint)exitCode) switch
    {
        0xC0000005 => "Program çöktü: geçersiz bellek erişimi (NULL gösterici veya dizi sınırı dışı).",
        0xC0000094 => "Program çöktü: sıfıra bölme.",
        0xC00000FD => "Program çöktü: yığın taşması (bitmeyen özyineleme olabilir).",
        0xC000008E => "Program çöktü: ondalıklı sayıda sıfıra bölme.",
        0xC0000409 => "Program çöktü: dizi sınırı aşıldı (yığın bozuldu).",
        _ => $"Program hata koduyla sonlandı ({exitCode}). main fonksiyonu 0 döndürmeli."
    };
}
