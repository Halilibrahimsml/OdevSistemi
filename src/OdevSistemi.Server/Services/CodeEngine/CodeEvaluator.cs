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
/// Final İster 4 (kod sorularının otomatik puanlanması) + 2, 3, 5, 6'nın birleşimi:
/// derle → testleri çalıştır → karmaşıklığı ölç → puanla.
///
/// PUAN FORMÜLÜ (eğitmen ağırlıkları her soru için ayarlayabilir, varsayılan %70 / %30):
///   puan = soru puanı × ( TestAğırlığı × geçen test oranı + KarmaşıklıkAğırlığı × karmaşıklık puanı ) / 100
///   karmaşıklık puanı = (zaman uygunsa 0,5) + (bellek uygunsa 0,5)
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

        if (string.IsNullOrWhiteSpace(code))
            return Empty(tests.Count, "Cevap boş bırakıldı.");

        using var slot = await _runner.AcquireSlotAsync(ct);   // aynı anda en fazla N değerlendirme
        using var workspace = new CodeWorkspace();

        CompileResult compile = await _runner.CompileAsync(code, workspace, ct);
        if (!compile.Success)
            return Empty(tests.Count, compile.Output);

        List<TestCaseResultDto> results = await _tests.RunTestsAsync(compile.ExePath!, tests, ct);
        int passed = results.Count(r => r.Passed);

        ComplexityReportDto? complexity = null;
        bool timeOk = false, spaceOk = false;
        if (passed > 0)
        {
            complexity = await _complexity.AnalyzeAsync(compile.ExePath!, question.ComplexityInput, ct);
            timeOk = ComplexityFitter.IsOk(complexity.TimeComplexity, question.ExpectedTimeComplexity);
            spaceOk = ComplexityFitter.IsOk(complexity.SpaceComplexity, question.ExpectedSpaceComplexity);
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
        double complexityPart = passed > 0 ? (timeOk ? 0.5 : 0) + (spaceOk ? 0.5 : 0) : 0;

        // Ağırlıklar toplamı 100 değilse (eski kayıt vb.) oranla normalleştir.
        double weightSum = testWeight + complexityWeight;
        if (weightSum <= 0)
            return Math.Round(maxPoints * testPart, 2);

        return Math.Round(maxPoints * (testWeight * testPart + complexityWeight * complexityPart) / weightSum, 2);
    }

    private static CodeEvaluation Empty(int totalTests, string message)
        => new(false, message, 0, totalTests, new List<TestCaseResultDto>(), null, false, false, 0, false);
}
