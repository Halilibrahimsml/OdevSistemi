using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using OdevSistemi.Server.Data;
using OdevSistemi.Server.Entities;
using OdevSistemi.Server.Hubs;
using OdevSistemi.Shared;
using OdevSistemi.Shared.Contracts;

namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>
/// Kod değerlendirme kuyruğu. Gönderim anında sadece gönderim numarası buraya eklenir;
/// öğrenci beklemez. Aynı gönderim kuyruğa iki kez girmez.
/// </summary>
public sealed class CodeGradingQueue
{
    private readonly Channel<int> _channel = Channel.CreateUnbounded<int>();
    private readonly ConcurrentDictionary<int, byte> _queued = new();

    public void Enqueue(int submissionId)
    {
        if (_queued.TryAdd(submissionId, 0)) 
            _channel.Writer.TryWrite(submissionId);
    //Bu numara zaten kutuda mı?" kontrolü. Aynı kâğıt iki kez okunmasın diye.
    }

    /// <summary>Kuyrukta bekleyen + şu an değerlendirilen gönderim sayısı.</summary>
    public int PendingCount => _queued.Count;

    internal IAsyncEnumerable<int> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
    internal void MarkDone(int submissionId) => _queued.TryRemove(submissionId, out _);
}

/// <summary>
/// Arka planda sürekli çalışan servis: kuyruktaki gönderimlerin kod sorularını değerlendirir,
/// puanı veritabanına yazar, log'a kaydeder ve eğitmen ekranına bildirir.
/// Aynı anda MaxParallelJobs kadar gönderim değerlendirilir.
/// Sunucu açılırken yarım kalmış (puanlanmamış) gönderimler kuyruğa tekrar eklenir.
/// </summary>
/// CodeGradingWorker, bir BackgroundService. Program.cs'te AddHostedService<CodeGradingWorker>() satırıyla kayıtlı.
public sealed class CodeGradingWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly CodeGradingQueue _queue;
    private readonly CodeRunnerOptions _options;
    private readonly ILogger<CodeGradingWorker> _log;

    public CodeGradingWorker(IServiceScopeFactory scopes, CodeGradingQueue queue, CodeRunnerOptions options, ILogger<CodeGradingWorker> log)
    {
        _scopes = scopes;
        _queue = queue;
        _options = options;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RequeuePendingAsync(stoppingToken);
        //Servis başlarken önce yarım kalanlara bakıyor.
        //Sunucu önceki çalışmada değerlendirme sırasında kapandıysa,
        //puanlanmamış kod cevaplarını bulup kutuya geri atıyor.
        // Yani hiçbir öğrencinin kodu kaybolmuyor.

        int workers = Math.Max(1, _options.MaxParallelJobs);
        await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => Task.Run(() => ConsumeAsync(stoppingToken), stoppingToken)));
    }

    private async Task ConsumeAsync(CancellationToken ct)
    {
        try
        {
            await foreach (int submissionId in _queue.ReadAllAsync(ct))
            {
                try
                {
                    await GradeSubmissionAsync(submissionId, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;   // sunucu kapanıyor
                }
                catch (Exception ex)
                {
                    // Bir öğrencinin değerlendirmesindeki hata diğerlerini durdurmasın.
                    _log.LogError(ex, "Gönderim {Id} değerlendirilirken hata oluştu.", submissionId);
                }
                finally
                {
                    _queue.MarkDone(submissionId);
                }
            }
        }
        catch (OperationCanceledException) { /* sunucu kapanıyor */ }
    }

    /// <summary>Bir gönderimin bekleyen bütün kod sorularını değerlendirir ve toplam puanı günceller.</summary>
    private async Task GradeSubmissionAsync(int submissionId, CancellationToken ct)
    {
        using IServiceScope scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var evaluator = scope.ServiceProvider.GetRequiredService<CodeEvaluator>();
        var fileLog = scope.ServiceProvider.GetRequiredService<SubmissionLogger>();
        var hub = scope.ServiceProvider.GetRequiredService<IHubContext<ExamHub>>();

        Submission? sub = await db.Submissions
            .Include(s => s.Answers)
            .Include(s => s.Student)
            .FirstOrDefaultAsync(s => s.Id == submissionId, ct);
        if (sub is null)
            return;

        List<ExamQuestion> examQuestions = await db.ExamQuestions
            .Where(eq => eq.ExamId == sub.ExamId)
            .Include(eq => eq.Question!).ThenInclude(q => q.TestCases)
            .AsNoTracking()
            .ToListAsync(ct);

        var codeQuestions = examQuestions
            .Where(eq => eq.Question!.Type == QuestionType.Code)
            .ToDictionary(eq => eq.QuestionId);

        var pending = sub.Answers.Where(a => a.CompileSuccess == null && codeQuestions.ContainsKey(a.QuestionId)).ToList();
        if (pending.Count == 0)
            return;

        foreach (SubmissionAnswer answer in pending)
        {
            ExamQuestion eq = codeQuestions[answer.QuestionId];
            //Asıl iş Kod CodeEvaluator'a veriliyor.
            //O derliyor, test ediyor, karmaşıklığı ölçüyor ve puanlıyor
            CodeEvaluation result = await evaluator.EvaluateAsync(answer.Answer, eq.Question!, eq.Points, ct);
            result.ApplyTo(answer);
            //Sonuç veritabanındaki cevaba yazılıyor: derlendi mi, kaç test geçti,
            //ölçülen karmaşıklık, puan. Raporlar ekranı bu alanları okuyor.
            await fileLog.LogAsync("CODE",
                $"Öğrenci={sub.StudentId} Sınav={sub.ExamId} Soru={answer.QuestionId} " +
                $"Derlendi={(result.Compiled ? "Evet" : "Hayır")} Test={result.PassedTests}/{result.TotalTests} " +
                $"Zaman={result.Complexity?.TimeText ?? "-"} Bellek={result.Complexity?.SpaceText ?? "-"} Puan={result.Points}/{eq.Points}");
        }
        //Öğrencinin toplam puanı yeniden hesaplanıyor: bütün soruların puanları toplamı
        //(çoktan seçmeli + klasik + kod). Veritabanına kaydediliyor.
        sub.Score = Math.Round(sub.Answers.Sum(a => a.Points), 2);
        sub.CorrectCount = sub.Answers.Count(a => a.IsCorrect);
        await db.SaveChangesAsync(ct);

        string name = sub.Student?.FullName ?? "";
        await fileLog.LogAsync("GRADED",
            $"Öğrenci={sub.StudentId} ({name}) Sınav={sub.ExamId} KayıtId={sub.Id} SonPuan={sub.Score}/{sub.MaxScore}");

        // Eğitmen ekranı (dinliyorsa) son puanla güncellensin.
        await hub.Clients.Group(ExamHub.InstructorsGroup).SendAsync(HubEvents.SubmissionReceived,
            new SubmissionNoticeDto(sub.StudentId, name, sub.ExamId, sub.Score, sub.MaxScore, sub.SubmittedAt), ct);
    }

    /// <summary>Sunucu kapanırken yarım kalan değerlendirmeleri açılışta kuyruğa geri ekler.</summary>
    private async Task RequeuePendingAsync(CancellationToken ct)
    {
        using IServiceScope scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        IQueryable<int> codeQuestionIds = db.Questions.Where(q => q.Type == QuestionType.Code).Select(q => q.Id);
        List<int> ids = await db.SubmissionAnswers
            .Where(a => a.CompileSuccess == null && codeQuestionIds.Contains(a.QuestionId))
            .Select(a => a.SubmissionId)
            .Distinct()
            .ToListAsync(ct);

        foreach (int id in ids)
            _queue.Enqueue(id);

        if (ids.Count > 0)
            _log.LogInformation("{Count} gönderimin kod değerlendirmesi yarım kalmıştı, kuyruğa eklendi.", ids.Count);
    }
}
