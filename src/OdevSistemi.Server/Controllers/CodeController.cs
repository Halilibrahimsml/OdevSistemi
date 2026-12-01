using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OdevSistemi.Server.Data;
using OdevSistemi.Server.Entities;
using OdevSistemi.Server.Services.CodeEngine;
using OdevSistemi.Shared;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.Server.Controllers;

/// <summary>
/// Kod motorunu denemek için (sadece eğitmen).
///   POST /api/code/try               gövde: { "code": "...", "input": "5" }   → tek çalıştırma
///   POST /api/code/test/{soruId}     gövde: { "code": "..." }                 → sorunun tüm testleri
/// Eğitmen bir kod sorusu eklerken kendi çözümünü burada deneyebilir;
/// biz de motoru arayüzler hazır olmadan test ediyoruz.
/// </summary>
[ApiController]
[Route("api/code")]
[Authorize(Roles = "Instructor")]
public class CodeController : ControllerBase
{
    private readonly CodeRunner _runner;
    private readonly TestRunner _tests;
    private readonly ComplexityAnalyzer _complexity;
    private readonly CodeEvaluator _evaluator;
    private readonly AppDbContext _db;

    public CodeController(CodeRunner runner, TestRunner tests, ComplexityAnalyzer complexity, CodeEvaluator evaluator, AppDbContext db)
    {
        _runner = runner;
        _tests = tests;
        _complexity = complexity;
        _evaluator = evaluator;
        _db = db;
    }

    public record CodeTryRequest(string Code, string? Input);
    public record CodeTestRequest(string Code);
    public record CodeEvaluateRequest(string Code, double? Points);

    [HttpPost("try")]
    public async Task<IActionResult> Try(CodeTryRequest request, CancellationToken ct)
    {
        using var slot = await _runner.AcquireSlotAsync(ct);
        using var workspace = new CodeWorkspace();

        CompileResult compile = await _runner.CompileAsync(request.Code, workspace, ct);
        if (!compile.Success)
            return Ok(new { compiled = false, compileOutput = compile.Output });

        RunResult run = await _runner.RunAsync(compile.ExePath!, request.Input ?? "", ct: ct);
        return Ok(new
        {
            compiled = true,
            compileOutput = compile.Output,   // başarılı derlemede uyarılar (warning) olabilir
            run.Stdout,
            run.Stderr,
            run.ExitCode,
            run.TimedOut,
            run.MemoryExceeded,
            run.Crashed,
            run.OutputTruncated,
            ElapsedMs = Math.Round(run.ElapsedMs, 1),
            CpuMs = Math.Round(run.CpuMs, 1),
            PeakMemoryKb = run.PeakMemoryBytes / 1024,
            PeakWorkingSetKb = run.PeakWorkingSetBytes / 1024
        });
    }

    [HttpPost("test/{questionId:int}")]
    public async Task<ActionResult<CodeRunReportDto>> TestQuestion(int questionId, CodeTestRequest request, CancellationToken ct)
    {
        Question? question = await _db.Questions
            .Include(q => q.TestCases)
            .AsNoTracking()
            .FirstOrDefaultAsync(q => q.Id == questionId, ct);

        if (question is null)
            return NotFound(new { message = "Soru bulunamadı." });
        if (question.Type != QuestionType.Code)
            return BadRequest(new { message = "Bu soru bir kod sorusu değil." });
        if (question.TestCases.Count == 0)
            return BadRequest(new { message = "Bu sorunun hiç test senaryosu yok." });

        // Eğitmen tüm testlerin içeriğini görebilir (gizli testler dahil).
        return await _tests.CompileAndTestAsync(request.Code, question.TestCases.Select(TestInput.From), ct);
    }

    /// <summary>
    /// POST /api/code/complexity/{soruId}   gövde: { "code": "..." }
    /// Kodun zaman ve bellek karmaşıklığını ölçer, sorudaki beklenen değerlerle karşılaştırır.
    /// Birkaç saniye sürebilir (program giderek büyüyen girdilerle defalarca çalıştırılır).
    /// </summary>
    [HttpPost("complexity/{questionId:int}")]
    public async Task<IActionResult> MeasureComplexity(int questionId, CodeTestRequest request, CancellationToken ct)
    {
        Question? question = await _db.Questions.AsNoTracking().FirstOrDefaultAsync(q => q.Id == questionId, ct);
        if (question is null)
            return NotFound(new { message = "Soru bulunamadı." });
        if (question.Type != QuestionType.Code)
            return BadRequest(new { message = "Bu soru bir kod sorusu değil." });

        using var slot = await _runner.AcquireSlotAsync(ct);
        using var workspace = new CodeWorkspace();

        CompileResult compile = await _runner.CompileAsync(request.Code, workspace, ct);
        if (!compile.Success)
            return Ok(new { compiled = false, compileOutput = compile.Output });

        ComplexityReportDto report = await _complexity.AnalyzeAsync(compile.ExePath!, question.ComplexityInput, ct);
        return Ok(new
        {
            compiled = true,
            expectedTime = question.ExpectedTimeComplexity.ToText(),
            expectedSpace = question.ExpectedSpaceComplexity.ToText(),
            timeOk = ComplexityFitter.IsOk(report.TimeComplexity, question.ExpectedTimeComplexity),
            spaceOk = ComplexityFitter.IsOk(report.SpaceComplexity, question.ExpectedSpaceComplexity),
            report
        });
    }

    /// <summary>
    /// POST /api/code/evaluate/{soruId}   gövde: { "code": "...", "points": 40 }
    /// Bir kod cevabını, sınav gönderiminde arka planda yapılacak değerlendirmenin AYNISIYLA puanlar
    /// (derleme + testler + karmaşıklık + puan formülü). Puan verilmezse sorunun varsayılan puanı kullanılır.
    /// </summary>
    [HttpPost("evaluate/{questionId:int}")]
    public async Task<IActionResult> Evaluate(int questionId, CodeEvaluateRequest request, CancellationToken ct)
    {
        Question? question = await _db.Questions
            .Include(q => q.TestCases)
            .AsNoTracking()
            .FirstOrDefaultAsync(q => q.Id == questionId, ct);
        if (question is null)
            return NotFound(new { message = "Soru bulunamadı." });
        if (question.Type != QuestionType.Code)
            return BadRequest(new { message = "Bu soru bir kod sorusu değil." });

        double maxPoints = request.Points ?? question.DefaultPoints;
        CodeEvaluation result = await _evaluator.EvaluateAsync(request.Code, question, maxPoints, ct);
        return Ok(new
        {
            maxPoints,
            question.TestWeight,
            question.ComplexityWeight,
            expectedTime = question.ExpectedTimeComplexity.ToText(),
            expectedSpace = question.ExpectedSpaceComplexity.ToText(),
            result
        });
    }
}
