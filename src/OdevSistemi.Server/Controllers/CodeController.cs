using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OdevSistemi.Server.Services.CodeEngine;

namespace OdevSistemi.Server.Controllers;

/// <summary>
/// Kod motorunu denemek için.
///   POST /api/code/try   gövde: { "code": "...C kodu...", "input": "5" }
/// Sadece eğitmen kullanabilir. Eğitmen bir kod sorusu eklerken kendi çözümünü burada deneyebilir;
/// biz de motoru arayüzler hazır olmadan test ediyoruz.
/// </summary>
[ApiController]
[Route("api/code")]
[Authorize(Roles = "Instructor")]
public class CodeController : ControllerBase
{
    private readonly CodeRunner _runner;

    public CodeController(CodeRunner runner) => _runner = runner;

    public record CodeTryRequest(string Code, string? Input);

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
            PeakMemoryKb = run.PeakMemoryBytes / 1024
        });
    }
}
