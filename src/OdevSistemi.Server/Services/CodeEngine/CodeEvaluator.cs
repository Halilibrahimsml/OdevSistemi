using OdevSistemi.Server.Entities;
using OdevSistemi.Shared;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>Bir kod cevabının tam değerlendirme sonucu.</summary>
public record CodeEvaluation(
    bool Compiled,
    string CompileOutput,
    int PassedTests,
    int TotalTests,
    List<TestCaseResultDto> Tests,
    ComplexityReportDto? Complexity,   // hiç test geçmediyse ölçülmez (null)
    bool TimeOk,
    bool SpaceOk,
    double Points,
    bool IsCorrect)
{
    /// <summary>Sonucu veritabanındaki cevap kaydına yazar (raporlar bu alanları okur).</summary>
    public void ApplyTo(SubmissionAnswer answer)
    {
        answer.CompileSuccess = Compiled;
        answer.CompileOutput = Compiled ? null : Limit(CompileOutput, 4000);
        answer.PassedTests = PassedTests;
        answer.TotalTests = TotalTests;
        answer.MeasuredTimeComplexity = Complexity?.TimeComplexity;
        answer.MeasuredSpaceComplexity = Complexity?.SpaceComplexity;
        answer.TimeComplexityOk = Compiled ? TimeOk : null;
        answer.SpaceComplexityOk = Compiled ? SpaceOk : null;
        answer.Points = Points;
        answer.IsCorrect = IsCorrect;
    }

    private static string Limit(string s, int max) => s.Length <= max ? s : s[..max] + "\n...";
}

/// <summary>
///(kod sorularının otomatik puanlanması) + 2, 3, 5, 6'nın birleşimi:
/// derle → testleri çalıştır → karmaşıklığı ölç → puanla.
///
/// PUAN FORMÜLÜ (eğitmen ağırlıkları her soru için ayarlayabilir, varsayılan %70 / %30):
/// puan = soru puanı × ( TestAğırlığı × geçen test oranı + KarmaşıklıkAğırlığı × karmaşıklık puanı ) / 100
/// karmaşıklık puanı = (zaman uygunsa 0,5) + (bellek uygunsa 0,5)
/// Hiç test geçemeyen kodun karmaşıklığı ölçülmez ve karmaşıklık puanı alamaz
/// (yoksa boş bir main() "O(1)" ölçülüp bedava puan alırdı).
/// </summary>
public sealed class CodeEvaluator
{
    private readonly CodeRunner _runner;
    private readonly TestRunner _tests;
    private readonly ComplexityAnalyzer _complexity;

    public CodeEvaluator(CodeRunner runner, TestRunner tests, ComplexityAnalyzer complexity)
    {
        _runner = runner;
        _tests = tests;
        _complexity = complexity;
    }

    /// <param name="question">TestCases'i yüklenmiş kod sorusu.</param>
    /// <param name="maxPoints">Sorunun bu sınavdaki puanı (ExamQuestion.Points).</param>
    public async Task<CodeEvaluation> EvaluateAsync(string code, Question question, double maxPoints, CancellationToken ct = default)
    {
        List<TestInput> tests = question.TestCases.OrderBy(t => t.OrderNo).Select(TestInput.From).ToList();
        
        //Kod boşsa direkt 0 puan.
        if (string.IsNullOrWhiteSpace(code))
            return Empty(tests.Count, "Cevap boş bırakıldı.");

        using var slot = await _runner.AcquireSlotAsync(ct);   // aynı anda en fazla N değerlendirme
        using var workspace = new CodeWorkspace();

        //gcc ile derleniyor. Derlenmezse 0 puan, hata mesajı kaydediliyor.
        CompileResult compile = await _runner.CompileAsync(code, workspace, ct);
        if (!compile.Success)
            return Empty(tests.Count, compile.Output);

        //Program bütün testlerle (örnek + gizli) çalıştırılıyor. Her testte programın çıktısı
        //beklenen çıktıyla karşılaştırılıyor. passed = geçen test sayısı.
        List<TestCaseResultDto> results = await _tests.RunTestsAsync(compile.ExePath!, tests, ct);
        int passed = results.Count(r => r.Passed);

        ComplexityReportDto? complexity = null;
        bool timeOk = false, spaceOk = false;
        
        //Kod en az bir test geçtiyse karmaşıklık ölçülüyor. Hiç test geçmezse karmaşıklık ölçülmez.
        if (passed > 0)
        {   
            complexity = await _complexity.AnalyzeAsync(compile.ExePath!, question.ComplexityInput, ct);
            //Zaman ve bellek karmaşıklığını ölçüyor ve eğitmenin belirlediği sınırlarla karşılaştırıyor.
            timeOk = ComplexityFitter.IsOk(complexity.TimeComplexity, question.ExpectedTimeComplexity);
            //Ölçülen zaman karmaşıklığı uygun mu? (evet/hayır)
            spaceOk = ComplexityFitter.IsOk(complexity.SpaceComplexity, question.ExpectedSpaceComplexity);
            //Ölçülen bellek karmaşıklığı uygun mu? (evet/hayır)

            //uYGUN=ComplexityFitter.cs içindeki IsOk metodu
            //Ölçülen, beklenenden kötü değilse uygun sayılıyor. Örneğin O(n) beklenen bir soruda O(1) çözüm de kabul.
            //  Karmaşıklıklar enum'da küçükten büyüğe sıralı (O(1) = 1, O(n) = 3, O(n²) = 5…), 
            // bu yüzden basit bir <= karşılaştırması yetiyor.
        }

        double points = Score(maxPoints, question.TestWeight, question.ComplexityWeight, passed, tests.Count, timeOk, spaceOk);
        bool isCorrect = tests.Count > 0 && passed == tests.Count && timeOk && spaceOk;

        return new CodeEvaluation(true, compile.Output, passed, tests.Count, results, complexity, timeOk, spaceOk, points, isCorrect);
    }

    /// <summary>Puan formülü (SAF fonksiyon: birim testi yazılabilir).</summary>
    public static double Score(double maxPoints, int testWeight, int complexityWeight,
                               int passed, int total, bool timeOk, bool spaceOk)
    {
        double testPart = total > 0 ? (double)passed / total : 0;
        //Test kısmı = geçen test / toplam test. Örneğin 4 testten 3'ü geçtiyse 0,75.
        double complexityPart = passed > 0 ? (timeOk ? 0.5 : 0) + (spaceOk ? 0.5 : 0) : 0;
        //Zaman uygunsa +0,5 ve bellek uygunsa +0,5
        //İkiside uygunsa 1, Hiç test geçmediyse karmaşıklık puanı 0.
        // Ağırlıklar toplamı 100 değilse (eski kayıt vb.) oranla normalleştir.
        double weightSum = testWeight + complexityWeight;
        if (weightSum <= 0)
            return Math.Round(maxPoints * testPart, 2);

        return Math.Round(maxPoints * (testWeight * testPart + complexityWeight * complexityPart) / weightSum, 2);
        //Ağırlıklar eğitmenin soruya girdiği değerler. Varsayılan test %70, karmaşıklık %30.
        //puan = soruPuanı × (TestAğırlığı × testKısmı + KarmaşıklıkAğırlığı × karmaşıklıkKısmı) / 100
    }

    private static CodeEvaluation Empty(int totalTests, string message)
        => new(false, message, 0, totalTests, new List<TestCaseResultDto>(), null, false, false, 0, false);
}
