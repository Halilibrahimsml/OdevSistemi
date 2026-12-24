using System.Diagnostics;
using System.Text;
using OdevSistemi.Shared;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>
/// derlenmiş programı giderek büyüyen girdilerle çalıştırıp
/// işlemci süresini ve en yüksek belleği ölçer, ardından ComplexityFitter ile karmaşıklık sınıfını bulur.
///
/// Ölçüm planı (n merdiveni):
///   1) n = 16'dan başla. Program çok hızlıysa n'i 4 katına, değilse 2 katına çıkar.
///   2) Program yeterince uzun çalışınca (hedef süre), en büyük n'e gelince ya da süre/bellek sınırına takılınca dur.
///   3) Program bir anda çok yavaşladıysa (ör. n=32'de 30 ms, n=64'te süre aşımı → üstel olabilir),
///      aradaki değerleri küçük adımlarla tekrar ölç ki büyüme eğilimi görülebilsin.
/// </summary>
public sealed class ComplexityAnalyzer
{
    public const long StartN = 16;
    public const long NumberMaxN = 1L << 30;   // ~1 milyar (int sınırının altında)
    public const long ArrayMaxN = 1L << 21;    // ~2 milyon sayı (~16 MB girdi)

    /// <summary>Rastgele dizi girdisi her öğrenci için AYNI olsun diye sabit tohum (adil ölçüm).</summary>
    private const int RandomSeed = 2026;

    private readonly CodeRunner _runner;

    public ComplexityAnalyzer(CodeRunner runner) => _runner = runner;

    public async Task<ComplexityReportDto> AnalyzeAsync(string exePath, ComplexityInputKind kind, CancellationToken ct = default)
    {
        CodeRunnerOptions o = _runner.Options;
        long maxN = kind == ComplexityInputKind.Array ? ArrayMaxN : NumberMaxN;
        var clock = Stopwatch.StartNew();
        var samples = new List<ComplexitySampleDto>();
        string? stopNote = null;
        long? failedN = null;
        bool reachedMaxN = false;

        // ---------- 1) n merdiveni ----------
        long n = StartN;

        //Toplam 15 saniye dolana kadar dene."
      //Bu, ölçüm sonsuza kadar sürmesin diye konmuş bir sınır.
        while (clock.ElapsedMilliseconds < o.ComplexityBudgetMs)
        {
            RunResult r = await RunOnceAsync(exePath, kind, n, ct);

            if (r.TimedOut) { failedN = n; break; } // süre aşıldı → dur
            if (r.MemoryExceeded) { stopNote = $"n = {n} için bellek sınırı aşıldı."; break; } // bellek aşıldı → dur
            if (r.Crashed) { stopNote = $"Program n = {n} büyüklüğündeki girdide çöktü (bellek ayrılamamış ya da sabit boyutlu bir dizi taşmış olabilir); bu noktadan sonra ölçülemedi."; break; }

            samples.Add(Sample(n, r)); //Her deneme deftere yazılıyor.
            if (n >= maxN) { reachedMaxN = true; break; } // en büyük n'e geldik → dur
            if (r.CpuMs >= o.ComplexityTargetCpuMs) break; // 500 ms sürdü → yeterli → dur

            long factor = r.CpuMs < o.ComplexityMinCpuMs / 2.0 ? 4 : 2;   // n büyütülüyor. Program çok hızlıysa
            // daha büyük adım atılıyor, zaman kaybedilmesin diye.
            n = Math.Min(n * factor, maxN);
        }

        // ---------- 2) Ani yavaşlama: Program bir anda süre sınırına takıldıysa arayı küçük adımlarla ölç ----------
        if (failedN is long fail && samples.Count > 0 && samples[^1].CpuMs < o.ComplexityRunTimeoutMs / 16.0)
        {
            long lastGood = samples[^1].N;
            long step = Math.Max(1, lastGood / 16);
            for (long m = lastGood + step; m < fail && clock.ElapsedMilliseconds < o.ComplexityBudgetMs; m += step)
            {
                RunResult r = await RunOnceAsync(exePath, kind, m, ct);
                if (r.TimedOut || r.MemoryExceeded || r.Crashed) break;
                samples.Add(Sample(m, r));
                if (r.CpuMs >= o.ComplexityTargetCpuMs) break;
            }
        }

        if (clock.ElapsedMilliseconds >= o.ComplexityBudgetMs && stopNote is null && !reachedMaxN)
            stopNote = "Ölçüm süre bütçesi doldu.";

        // ---------- 3) Sınıflandırma ----------
        var (time, order, timeNote) = ComplexityFitter.FitTime(samples, o.ComplexityMinCpuMs, reachedMaxN);
        var (space, spaceNote) = ComplexityFitter.FitSpace(samples);

        return new ComplexityReportDto
        {
            InputKind = kind,
            TimeComplexity = time,
            SpaceComplexity = space,
            EmpiricalTimeOrder = order,
            TimeNote = Join(timeNote, stopNote),
            SpaceNote = spaceNote,
            Samples = samples.OrderBy(s => s.N).ToList(),
            DurationMs = Math.Round(clock.Elapsed.TotalMilliseconds)
        };
    }

    private Task<RunResult> RunOnceAsync(string exePath, ComplexityInputKind kind, long n, CancellationToken ct)
        => _runner.RunAsync(exePath, CreateInput(kind, n), _runner.Options.ComplexityRunTimeoutMs, ct);

    /// <summary>
    /// Eğitmenin seçtiği girdi türüne göre stdin üretir:
    ///   Number: sadece "n"
    ///   Array : önce "n", sonra n tane rastgele tam sayı (-1.000.000 ile 1.000.000 arası)
    /// </summary>
    public static string CreateInput(ComplexityInputKind kind, long n)
    {
        if (kind != ComplexityInputKind.Array)
            return n + "\n";

        var random = new Random(RandomSeed);
        var sb = new StringBuilder(capacity: (int)Math.Min(n * 9 + 16, int.MaxValue));
        sb.Append(n).Append('\n');
        for (long i = 0; i < n; i++)
        {
            sb.Append(random.Next(-1_000_000, 1_000_001));
            sb.Append(i + 1 < n ? ' ' : '\n');
        }
        return sb.ToString();
    }

    private static ComplexitySampleDto Sample(long n, RunResult r) => new()
    {
        N = n,
        CpuMs = Math.Round(r.CpuMs, 1),
        MemoryKb = r.PeakWorkingSetBytes / 1024   // programın gerçekten dokunduğu bellek
    };

    private static string? Join(string? a, string? b)
        => a is null ? b : b is null ? a : a + " " + b;
}
