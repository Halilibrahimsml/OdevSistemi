using OdevSistemi.Shared;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>
/// Final İster 5-6: ölçümlerden (n, süre, bellek) karmaşıklık sınıfını bulan SAF fonksiyonlar.
/// Veritabanına ve programa bağlı değildir; bu yüzden örnek sayılarla birim testi yazılabilir.
///
/// ZAMAN için yöntem (eğri uydurma):
///   Her aday sınıf için t ≈ c · f(n) varsayılır (f = 1, log n, n, n log n, n², n³, 2ⁿ).
///   Doğru sınıfta t / f(n) oranı bütün ölçümlerde yaklaşık SABİT kalır.
///   Bu yüzden her aday için ln(t) − ln(f(n)) değerlerinin varyansı hesaplanır; en küçük varyans en iyi uyumdur.
///   Ölçüm gürültüsü yüzünden iki sınıf çok yakın çıkarsa DAHA BASİT olan seçilir (şüphe öğrenci lehine).
///
/// BELLEK için yöntem:
///   En küçük n'deki bellek "taban" kabul edilir; artış (bellek − taban) n ile hangi hızda büyüyor ona bakılır.
///   Bellek ölçümü süreye göre çok kararlı olduğu için log-log eğimi yeterlidir.
/// </summary>
public static class ComplexityFitter
{
    /// <summary>İki sınıfın uyum farkı bu kadardan küçükse basit olan seçilir (≈ %14 ölçüm gürültüsü).</summary>
    public const double SimplicityTolerance = 0.02;

    /// <summary>Bellek artışı bundan küçükse "artmıyor" kabul edilir (Windows belleği 4 KB'lık sayfalarla verir).</summary>
    public const long SpaceGrowthThresholdBytes = 16 * 1024;

    private static readonly ComplexityClass[] TimeCandidates =
    {
        ComplexityClass.O1, ComplexityClass.OLogN, ComplexityClass.ON, ComplexityClass.ONLogN,
        ComplexityClass.ON2, ComplexityClass.ON3, ComplexityClass.O2N
    };

    /// <summary>ln(f(n)): sayılar taşmasın diye (2ⁿ gibi) logaritma tarafında hesaplanır.</summary>
    public static double LogGrowth(ComplexityClass c, double n)
    {
        double lnN = Math.Log(n);
        double lnLog2N = Math.Log(Math.Max(Math.Log2(n), 1.0));
        return c switch
        {
            ComplexityClass.O1 => 0,
            ComplexityClass.OLogN => lnLog2N,
            ComplexityClass.ON => lnN,
            ComplexityClass.ONLogN => lnN + lnLog2N,
            ComplexityClass.ON2 => 2 * lnN,
            ComplexityClass.ON3 => 3 * lnN,
            ComplexityClass.O2N => n * Math.Log(2),
            _ => 0
        };
    }

    // =====================================================================
    // ZAMAN
    // =====================================================================
    /// <param name="samples">Başarıyla tamamlanmış çalıştırmalar (n'e göre sıralı olması gerekmez).</param>
    /// <param name="minCpuMs">Bundan kısa ölçümler gürültülü sayılır.</param>
    /// <param name="reachedMaxN">n en büyük değerine kadar sorunsuz çıkıldı mı.</param>
    public static (ComplexityClass Class, double? Order, string? Note) FitTime(
        IReadOnlyList<ComplexitySampleDto> samples, double minCpuMs, bool reachedMaxN)
    {
        if (samples.Count == 0)
            return (ComplexityClass.Unknown, null, "Program küçük girdilerde bile tamamlanamadı.");

        // Programın açılması (Windows'un programı yüklemesi) n'den bağımsız sabit bir süredir.
        // En kısa ölçüm bu açılış süresi kabul edilip her ölçümden çıkarılır; böylece sadece
        // girdiyle büyüyen iş kalır ve küçük n'lerde eğim yanlış çıkmaz.
        double startup = samples.Min(s => s.CpuMs);
        var adjusted = samples
            .Select(s => new ComplexitySampleDto { N = s.N, CpuMs = s.CpuMs - startup, MemoryKb = s.MemoryKb })
            .OrderBy(s => s.N)
            .ToList();

        // En büyük girdide bile süre eşiği aşılmadıysa program girdiyle büyümüyor demektir.
        // (Burada kalan 1-2 ms'lik farklar programın açılışındaki rastgele oynamalardır, büyüme değil.)
        if (adjusted.Max(s => s.CpuMs) < minCpuMs)
        {
            return reachedMaxN
                ? (ComplexityClass.O1, 0, "Program en büyük girdide bile ölçülemeyecek kadar hızlı; O(1) kabul edildi (O(log n) da olabilir).")
                : (ComplexityClass.Unknown, null, "Yeterli ölçüm yapılamadı.");
        }

        var points = adjusted.Where(s => s.CpuMs >= minCpuMs).ToList();//20 ms'den kısa ölçümler güvenilmez, atılıyor.
        if (points.Count < 2)
            points = adjusted.Where(s => s.CpuMs >= minCpuMs / 4.0).ToList();   // son çare: daha kısa ölçümler
        if (points.Count < 2)
            return (ComplexityClass.Unknown, null, "Büyüme eğilimini görmek için yeterli ölçüm yapılamadı.");

        // Her aday için ln(t) - ln(f(n)) değerlerinin varyansı: küçükse t/f(n) sabit, yani uyum iyi.
        var residuals = new Dictionary<ComplexityClass, double>();
        //Her aday için süre / f(n) oranının ne kadar değiştiğine bakıyoruz. Doğru adayda bu oran sabit kalıyor.
        foreach (ComplexityClass c in TimeCandidates) // 1, log n, n, n log n, n², n³, 2ⁿ
        {
            double[] r = points.Select(p => Math.Log(p.CpuMs) - LogGrowth(c, p.N)).ToArray();
            double mean = r.Average();
            residuals[c] = r.Select(x => (x - mean) * (x - mean)).Average();
        }

        double best = residuals.Values.Min();
        ComplexityClass chosen = TimeCandidates.First(c => residuals[c] <= best + SimplicityTolerance);
        //En az şaşan aday seçiliyor.
        //İki aday neredeyse eşitse, basit olan seçiliyor.
        double order = Math.Round(LogLogSlope(points.Select(p => ((double)p.N, p.CpuMs)).ToList()), 2);
        string? note = chosen == ComplexityClass.ON && residuals[ComplexityClass.ONLogN] <= best + SimplicityTolerance
            ? "O(n) ile O(n log n) ölçümle ayırt edilemeyecek kadar yakın; O(n) kabul edildi."
            : null;
        return (chosen, order, note);
    }

    // =====================================================================
    // BELLEK
    // =====================================================================
    public static (ComplexityClass Class, string? Note) FitSpace(IReadOnlyList<ComplexitySampleDto> samples)
    {
        if (samples.Count < 2)
            return (ComplexityClass.Unknown, "Bellek eğilimini görmek için yeterli ölçüm yapılamadı.");

        var ordered = samples.OrderBy(s => s.N).ToList();

        long baseKb = ordered.Min(s => s.MemoryKb);
        ///Her program, hiçbir şey yapmasa bile biraz bellek kullanıyor (yaklaşık 4 MB).
        ///  Bu taban kabul ediliyor. Sadece tabanın üstündeki artışa bakılıyor
        
        long maxGrowthKb = ordered.Max(s => s.MemoryKb) - baseKb;

        if (maxGrowthKb * 1024 < SpaceGrowthThresholdBytes)
            return (ComplexityClass.O1, "Bellek kullanımı girdi boyutuyla artmıyor.");

        // Artış en az bir sayfa (4 KB) olan ölçümler
        var growth = ordered
            .Select(s => ((double)s.N, (double)(s.MemoryKb - baseKb)))
            .Where(p => p.Item2 >= 4)
            .ToList();
        if (growth.Count < 2)
            return (ComplexityClass.Unknown, "Bellek yalnızca son ölçümde arttı; eğilim belirlenemedi.");

        double k = LogLogSlope(growth); //k=bellek artışı Büyüme hızını hesapla
        ComplexityClass c = k switch
        {
            < 0.5 => ComplexityClass.O1,// 0.5'ten küçükse O(1) kabul ediliyor 
            < 1.5 => ComplexityClass.ON,// 1.5'ten küçükse O(n) kabul ediliyor
            < 2.5 => ComplexityClass.ON2,// 2.5'ten küçükse O(n²) kabul ediliyor
            < 3.5 => ComplexityClass.ON3,// 3.5'ten küçükse O(n³) kabul ediliyor
            _ => ComplexityClass.O2N// 3.5'ten büyükse O(2ⁿ) kabul ediliyor
        };
        return (c, null);
    }

    // =====================================================================
    // KARŞILAŞTIRMA ( ve puanlama)
    // =====================================================================
    /// <summary>
    /// Ölçülen karmaşıklık beklenene uyuyor mu? Ölçülen, beklenenden kötü değilse uyar
    /// (O(n) beklenen bir soruda O(1) çözüm de kabul). Enum sıralı olduğu için sayı karşılaştırması yeterli.
    /// </summary>
    public static bool IsOk(ComplexityClass measured, ComplexityClass expected)
    {
        if (expected == ComplexityClass.Unknown) return true;    // eğitmen beklenen karmaşıklık belirtmemiş
        if (measured == ComplexityClass.Unknown) return false;   // ölçülemedi
        return measured <= expected;
    }

    /// <summary>En küçük kareler yöntemiyle ln(y)'nin ln(x)'e göre eğimi: y ≈ c·xᵏ ise k.</summary>
    public static double LogLogSlope(IReadOnlyList<(double X, double Y)> points)
    {
        var p = points.Where(q => q.X > 0 && q.Y > 0).Select(q => (Math.Log(q.X), Math.Log(q.Y))).ToList();
        if (p.Count < 2) return 0;
        double mx = p.Average(q => q.Item1), my = p.Average(q => q.Item2);
        double num = p.Sum(q => (q.Item1 - mx) * (q.Item2 - my));
        double den = p.Sum(q => (q.Item1 - mx) * (q.Item1 - mx));
        return den == 0 ? 0 : num / den;
    }
}
