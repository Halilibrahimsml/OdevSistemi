namespace OdevSistemi.StudentUI;

/// <summary>
/// Demo modunda "Çalıştır" butonu için sahte sonuç üretir. Kod GERÇEKTEN derlenmez/çalıştırılmaz.
/// Sadece ekranın (hata listesi, test sonuçları) sunucu olmadan denenebilmesi içindir.
/// </summary>
public static class DemoCodeRunner
{
    public static async Task<RunResult> RunAsync(ExamQuestion q, string code)
    {
        await Task.Delay(600);   // derleme süresi hissi

        // Basit "derleme" kontrolleri
        var errors = new List<CompileError>();
        if (!code.Contains("main"))
            errors.Add(new CompileError { Line = 1, Column = 1, Message = "undefined reference to `main'" });

        int open = code.Count(c => c == '{'), close = code.Count(c => c == '}');
        if (open != close)
            errors.Add(new CompileError
            {
                Line = Math.Max(1, code.Split('\n').Length),
                Column = 1,
                Message = open > close ? "expected '}' at end of input" : "expected declaration before '}' token"
            });

        if (errors.Count > 0)
            return new RunResult
            {
                Compiled = false,
                Errors = errors,
                Message = "Demo modu: kod gerçekten derlenmedi, yalnızca basit kontroller yapıldı."
            };

        // "Çalıştırma": printf varsa testleri geçmiş say, yoksa çıktı boş
        bool prints = code.Contains("printf");
        var tests = q.SampleTests.Select((t, i) => new TestRun
        {
            OrderNo = i + 1,
            Passed = prints,
            Input = t.Input,
            ExpectedOutput = t.ExpectedOutput,
            ActualOutput = prints ? t.ExpectedOutput : "",
            TimeMs = 3
        }).ToList();

        return new RunResult
        {
            Compiled = true,
            Tests = tests,
            Message = "Demo modu: kod gerçekten çalıştırılmadı."
        };
    }
}
