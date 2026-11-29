namespace OdevSistemi.Shared.Dtos;

/// <summary>Puan istatistikleri (genel veya bir sınıf için).</summary>
public class ScoreSummaryDto
{
    public int SubmissionCount { get; set; }
    public double? AverageScore { get; set; }
    public double? HighestScore { get; set; }
    public double? LowestScore { get; set; }
    public double? AverageSuccessPercent { get; set; }   // puan / maksimum puan, yüzde
    public double? AverageCorrectCount { get; set; }
}

/// <summary>Kod soruları istatistikleri. Oranlar yüzde (0-100); hesaplanamıyorsa null.</summary>
public class CodeSummaryDto
{
    public double? CompileSuccessRate { get; set; }       // derlenen kodların oranı
    public double? TestPassRate { get; set; }             // geçen test / toplam test
    public double? TimeComplexityOkRate { get; set; }     // zaman karmaşıklığı uyan cevapların oranı
    public double? SpaceComplexityOkRate { get; set; }    // bellek karmaşıklığı uyan cevapların oranı
}

/// <summary>Bir sınavın tam raporu.</summary>
public class ExamReportDto
{
    public int ExamId { get; set; }
    public string Title { get; set; } = "";
    public int DurationMinutes { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndsAt { get; set; }
    public int QuestionCount { get; set; }
    public double MaxScore { get; set; }

    public ScoreSummaryDto Overall { get; set; } = new();
    /// <summary>Sınavda kod sorusu yoksa null.</summary>
    public CodeSummaryDto? Code { get; set; }

    public List<ClassReportDto> Classes { get; set; } = new();
    public List<StudentReportDto> Students { get; set; } = new();
    public List<QuestionReportDto> Questions { get; set; } = new();
}

/// <summary>Sınıf bazlı rapor satırı.</summary>
public class ClassReportDto
{
    public string ClassName { get; set; } = "";
    public int StudentCount { get; set; }          // sınıftaki kayıtlı öğrenci sayısı
    public int SubmittedCount { get; set; }        // gönderim yapan öğrenci sayısı
    public ScoreSummaryDto Summary { get; set; } = new();
    public CodeSummaryDto? Code { get; set; }
    public List<string> NotSubmitted { get; set; } = new();   // "No Ad Soyad" listesi
}

/// <summary>Öğrenci bazlı rapor satırı.</summary>
public class StudentReportDto
{
    public int StudentId { get; set; }
    public string Username { get; set; } = "";
    public string FullName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public double Score { get; set; }
    public double MaxScore { get; set; }
    public double SuccessPercent { get; set; }
    public int CorrectCount { get; set; }
    public int QuestionCount { get; set; }
    public DateTime SubmittedAt { get; set; }
    public string ClientIp { get; set; } = "";

    // Kod soruları özeti (sınavda kod sorusu yoksa null)
    public int CodeQuestionCount { get; set; }
    public int? CodePassedTests { get; set; }
    public int? CodeTotalTests { get; set; }
    public int? TimeComplexityOkCount { get; set; }
    public int? SpaceComplexityOkCount { get; set; }
}

/// <summary>Soru bazlı istatistik.</summary>
public class QuestionReportDto
{
    public int QuestionId { get; set; }
    public int OrderNo { get; set; }
    public QuestionType Type { get; set; }
    public string Text { get; set; } = "";
    public double Points { get; set; }
    public int AnswerCount { get; set; }        // boş bırakmayan öğrenci sayısı
    public int CorrectCount { get; set; }
    public double? CorrectRate { get; set; }    // yüzde
    public double? AveragePoints { get; set; }

    // Sadece kod sorularında dolu
    public ComplexityClass? ExpectedTimeComplexity { get; set; }
    public ComplexityClass? ExpectedSpaceComplexity { get; set; }
    public CodeSummaryDto? Code { get; set; }
}

/// <summary>Bir öğrencinin bir sınavdaki soru soru detayı.</summary>
public class StudentExamReportDto
{
    public StudentReportDto Student { get; set; } = new();
    public List<StudentAnswerReportDto> Answers { get; set; } = new();
}

/// <summary>Öğrencinin bir soruya verdiği cevabın detayı (derleme, test ve karmaşıklık sonuçları dahil).</summary>
public class StudentAnswerReportDto
{
    public int QuestionId { get; set; }
    public int OrderNo { get; set; }
    public QuestionType Type { get; set; }
    public string Text { get; set; } = "";
    public double MaxPoints { get; set; }
    public double EarnedPoints { get; set; }
    public string Answer { get; set; } = "";              // kod sorusunda öğrencinin kodu
    public bool IsCorrect { get; set; }
    public string CorrectAnswerText { get; set; } = "";   // ÇS: "B) O(log n)", klasik: "printf / printf()", kod: boş

    // Sadece kod sorularında dolu
    public bool? CompileSuccess { get; set; }
    public string? CompileOutput { get; set; }
    public int? PassedTests { get; set; }
    public int? TotalTests { get; set; }
    public ComplexityClass? ExpectedTimeComplexity { get; set; }
    public ComplexityClass? ExpectedSpaceComplexity { get; set; }
    public ComplexityClass? MeasuredTimeComplexity { get; set; }
    public ComplexityClass? MeasuredSpaceComplexity { get; set; }
    public bool? TimeComplexityOk { get; set; }
    public bool? SpaceComplexityOk { get; set; }
}