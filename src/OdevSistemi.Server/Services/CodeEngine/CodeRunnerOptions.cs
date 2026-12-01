namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>
/// appsettings.json içindeki "CodeRunner" bölümü: derleyici yolu ve güvenlik sınırları.
/// Sunum bilgisayarında gcc PATH'te değilse GccPath'e tam yol yazılabilir:
/// "C:\\msys64\\ucrt64\\bin\\gcc.exe"
/// </summary>
public class CodeRunnerOptions
{
    /// <summary>gcc'nin yolu. PATH'teyse sadece "gcc" yeterli.</summary>
    public string GccPath { get; set; } = "gcc";

    /// <summary>Derleme en fazla bu kadar sürebilir (ms).</summary>
    public int CompileTimeoutMs { get; set; } = 15000;

    /// <summary>Bir test çalıştırması en fazla bu kadar sürebilir (ms). Sonsuz döngüye karşı koruma.</summary>
    public int RunTimeoutMs { get; set; } = 2000;

    /// <summary>Öğrenci programının kullanabileceği en fazla bellek (MB).</summary>
    public int MemoryLimitMb { get; set; } = 256;

    /// <summary>Programın çıktısından en fazla bu kadarı saklanır (KB). Sonsuz printf'e karşı koruma.</summary>
    public int MaxOutputKb { get; set; } = 64;

    /// <summary>Aynı anda en fazla kaç kod değerlendirmesi yapılır. Fazlası sırada bekler.</summary>
    public int MaxParallelJobs { get; set; } = 2;

    // ----- Karmaşıklık analizi -----

    /// <summary>Karmaşıklık ölçümünde tek bir çalıştırmanın süre sınırı (ms).</summary>
    public int ComplexityRunTimeoutMs { get; set; } = 3000;

    /// <summary>Program bu kadar işlemci süresi kullanınca n'i büyütmeyi bırakırız (yeterli ölçüm toplandı).</summary>
    public int ComplexityTargetCpuMs { get; set; } = 500;

    /// <summary>
    /// Açılış süresi çıkarıldıktan sonra bundan kısa süren ölçümler hesaba katılmaz (gürültü payı yüksek).
    /// Döngü sayacı okunamazsa (15,6 ms adımlı ölçüme düşülürse) bu değeri 50'ye çıkarmak gerekir.
    /// </summary>
    public int ComplexityMinCpuMs { get; set; } = 20;

    /// <summary>Bir kodun karmaşıklık analizi için toplam süre bütçesi (ms).</summary>
    public int ComplexityBudgetMs { get; set; } = 15000;
}
