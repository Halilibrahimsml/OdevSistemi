namespace OdevSistemi.Shared.Dtos;

// =====================================================================
// Final: kod değerlendirme sonuçları (2. kişi - kod motoru)
// Sunucu, öğrenci arayüzü ve eğitmen arayüzü aynı sınıfları kullanır.
// =====================================================================

/// <summary>Bir test senaryosunun sonucu.</summary>
public enum TestStatus
{
    Passed = 0,               // çıktı beklenenle aynı
    WrongAnswer = 1,          // program çalıştı ama çıktı farklı
    TimeLimitExceeded = 2,    // süre sınırı aşıldı (ör. sonsuz döngü)
    RuntimeError = 3,         // program çöktü (ör. geçersiz gösterici, sıfıra bölme)
    MemoryLimitExceeded = 4   // bellek sınırına ulaşıldı
}

/// <summary>Tek bir test senaryosunun sonucu.</summary>
public class TestCaseResultDto
{
    public int OrderNo { get; set; }
    public bool IsSample { get; set; }
    public TestStatus Status { get; set; }
    public bool Passed => Status == TestStatus.Passed;

    /// <summary>Kullanıcıya gösterilecek kısa açıklama: "Geçti", "Yanlış çıktı", "Süre aşıldı (2 sn)"...</summary>
    public string Message { get; set; } = "";

    // Gizli testlerde öğrenciye bu üç alan GÖNDERİLMEZ (null olur); sadece geçip geçmediği görünür.
    public string? Input { get; set; }
    public string? ExpectedOutput { get; set; }
    public string? ActualOutput { get; set; }

    public double CpuMs { get; set; }
}

/// <summary>Bir kodun derleme + test sonuçlarının tamamı.</summary>
public class CodeRunReportDto
{
    public bool Compiled { get; set; }
    /// <summary>gcc'nin mesajları. Derleme başarısızsa hatalar, başarılıysa varsa uyarılar.</summary>
    public string CompileOutput { get; set; } = "";
    public int PassedTests { get; set; }
    public int TotalTests { get; set; }
    public List<TestCaseResultDto> Tests { get; set; } = new();
}
