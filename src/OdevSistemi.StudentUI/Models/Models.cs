using OdevSistemi.Shared.Contracts;

namespace OdevSistemi.StudentUI;

// Arayüzün kendi iç modelleri.
// Sunucudan gelen StudentExamDto (Shared) burada ExamPackage'a çevrilir; ekranlar ve yerel yedek bunu kullanır.
// Giriş ve gönderim için Shared'daki LoginRequest / LoginResponse / SubmitExamDto kullanılır.

public class ExamOption
{
    /// "A", "B", "C"... Sunucuya da bu harf gönderilir (puanlama harfi kabul ediyor: "B" = "1").
    public string Key { get; set; } = "";
    public string Text { get; set; } = "";
}

/// Final: öğrencinin görebildiği örnek test (girdi ve beklenen çıktı).
public class SampleTest
{
    public string Input { get; set; } = "";
    public string ExpectedOutput { get; set; } = "";
}

public class ExamQuestion
{
    public int Id { get; set; }
    public string Type { get; set; } = "MultipleChoice";   // "MultipleChoice" | "Classic" | "Code"
    public string Text { get; set; } = "";
    public double Points { get; set; }
    public List<ExamOption> Options { get; set; } = new();

    // ===== Final: sadece kod sorularında (Type = "Code") dolu =====
    /// Editörde hazır gelen başlangıç kodu.
    public string StarterCode { get; set; } = "";
    /// Öğrenciye gösterilen örnek testler.
    public List<SampleTest> SampleTests { get; set; } = new();
    /// Gizli test sayısı (içerikleri öğrenciye gönderilmez).
    public int HiddenTestCount { get; set; }

    public bool IsCode => Type == "Code";
}

public class ExamPackage
{
    public int ExamId { get; set; }
    public string Title { get; set; } = "Sınav";
    public int DurationMinutes { get; set; }
    public int? RemainingSeconds { get; set; }
    public List<ExamQuestion> Questions { get; set; } = new();

    /// Sunucu kod sorusu için başlangıç kodu göndermezse editörde bu şablon açılır.
    public const string DefaultCTemplate =
        "#include <stdio.h>\n\nint main() {\n    // kodunuzu buraya yazın\n    return 0;\n}\n";

    /// Sunucunun gönderdiği sınav paketini ekranın kullandığı modele çevirir.
    public static ExamPackage FromDto(StudentExamDto dto)
    {
        // Toplam süre ve kalan süre sunucunun saatine (StartUtc/EndUtc) göre hesaplanır.
        // Kalan süreden güvenlik payı düşülür: sayaç biraz erken biter, gönderim süre içinde yetişir.
        int total = Math.Max(1, (int)Math.Round((dto.EndUtc - dto.StartUtc).TotalSeconds));
        int left = (int)Math.Floor((dto.EndUtc - DateTime.UtcNow).TotalSeconds) - AppConfig.AutoSubmitSafetySeconds;

        return new ExamPackage
        {
            ExamId = dto.ExamId,
            Title = dto.Title,
            DurationMinutes = (int)Math.Ceiling(total / 60.0),
            RemainingSeconds = Math.Clamp(left, 0, total),
            Questions = dto.Questions
                .OrderBy(q => q.Order)
                .Select(q => new ExamQuestion
                {
                    Id = q.Id,
                    Type = q.Type.ToString(),   // MultipleChoice / Classic / Code
                    Text = q.Text,
                    Points = q.Points,
                    Options = (q.Options ?? new List<string>())
                        .Select((text, i) => new ExamOption { Key = ((char)('A' + i)).ToString(), Text = text })
                        .ToList(),
                    // Final: kod sorularında başlangıç kodu ve SADECE örnek testler gelir (gizli testler gelmez).
                    StarterCode = q.Type == OdevSistemi.Shared.QuestionType.Code
                        ? (string.IsNullOrWhiteSpace(q.StarterCode) ? DefaultCTemplate : q.StarterCode)
                        : "",
                    SampleTests = (q.SampleTests ?? new List<SampleTestDto>())
                        .OrderBy(t => t.OrderNo)
                        .Select(t => new SampleTest { Input = t.Input, ExpectedOutput = t.ExpectedOutput })
                        .ToList()
                })
                .ToList()
        };
    }
}

// ===== Final: "Çalıştır" sonucu (arayüzün kendi modeli) =====
// Sunucunun RunCode cevabı geldiğinde bu modele çevrilecek; ekran sadece bunu tanır.

public class CompileError
{
    public int Line { get; set; }        // 1'den başlar; bilinmiyorsa 0
    public int Column { get; set; }
    public string Message { get; set; } = "";
    public bool IsWarning { get; set; }
}

public class TestRun
{
    public int OrderNo { get; set; }
    public bool Passed { get; set; }
    public string Input { get; set; } = "";
    public string ExpectedOutput { get; set; } = "";
    public string ActualOutput { get; set; } = "";
    public int TimeMs { get; set; }
    public string? Error { get; set; }   // "Süre aşımı", "Çalışma zamanı hatası" gibi
}

public class RunResult
{
    public bool Compiled { get; set; }
    public List<CompileError> Errors { get; set; } = new();
    public string? RawCompilerOutput { get; set; }
    public List<TestRun> Tests { get; set; } = new();
    public string? Message { get; set; }
}
