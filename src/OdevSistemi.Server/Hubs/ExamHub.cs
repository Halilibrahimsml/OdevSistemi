using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using OdevSistemi.Server.Services;
using OdevSistemi.Server.Services.CodeEngine;
using OdevSistemi.Shared;
using OdevSistemi.Shared.Contracts;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.Server.Hubs;

/// <summary>
/// İstemciler şu adrese bağlanır: http://EGITMEN_IP:{ServerInfo.Port}{ServerInfo.HubPath}?access_token=TOKEN
/// Token olmadan bağlanılamaz ([Authorize]).
/// Sınav başladıktan sonra öğrenci ile sunucu arasındaki bütün canlı konuşmalar buradan geçiyor.
/// </summary>
[Authorize]
public class ExamHub : Hub
{
    public const string StudentsGroup = "Students";
    public const string InstructorsGroup = "Instructors";

    private readonly ExamSessionManager _session;
    private readonly GradingService _grading;
    private readonly SubmissionLogger _logger;
    private readonly CodeGradingQueue _codeQueue;
    private readonly TestRunner _testRunner;

    public ExamHub(ExamSessionManager session, GradingService grading, SubmissionLogger logger,
                   CodeGradingQueue codeQueue, TestRunner testRunner)
    {
        _session = session; _grading = grading; _logger = logger; _codeQueue = codeQueue; _testRunner = testRunner;
    }

    private string? ClientIp => Context.GetHttpContext()?.Connection.RemoteIpAddress?.MapToIPv4().ToString();

    // ---------- Öğrenci bağlandıktan sonra çağırır ----------
    // Kimlik istemciden alınmıyor, giriş token'ından okunuyor: kimse başkası adına bağlanamaz.
    public async Task RegisterStudent()
    {
        if (!Context.User!.IsInRole("Student"))
            throw new HubException("Bu işlem sadece öğrenciler içindir.");

        int studentId = int.Parse(Context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string studentName = Context.User.FindFirstValue("full_name") ?? Context.User.Identity?.Name ?? "";

        var s = new ConnectedStudentDto(Context.ConnectionId, studentId, studentName, ClientIp, DateTime.UtcNow);
        _session.AddStudent(s);
        await Groups.AddToGroupAsync(Context.ConnectionId, StudentsGroup);

        await _logger.LogAsync("CONNECT", $"Öğrenci={studentId} ({studentName}) IP={s.Ip}");
        await Clients.Group(InstructorsGroup).SendAsync(HubEvents.StudentListChanged, _session.GetStudents());

        // Sınav başladıktan sonra bağlanan / kopup geri gelen öğrenci:
        // kodu daha önce doğru girdiyse sorular hemen gönderilir, girmediyse kod istenir.
        if (_session.ActivePayload is { } active && DateTime.UtcNow < active.EndUtc)
        {
            if (_session.IsVerified(studentId))
                await Clients.Caller.SendAsync(HubEvents.ReceiveExam, active);
            else
                await Clients.Caller.SendAsync(HubEvents.ExamCodeRequired, active.Title);
        }
    }

    // ---------- sınav kodu ----------
    // Öğrenci eğitmenin ekranındaki 6 haneli kodu girer. Doğruysa sorular SADECE bu öğrenciye gönderilir.
    // Dönüş: "" = başarılı, dolu ise hata mesajı (ekranda gösterilir).
    public async Task<string> JoinExam(string code)
    {
        var me = _session.GetStudent(Context.ConnectionId);
        if (me is null) return "Önce giriş yapmalısınız.";

        StudentExamDto? active = _session.ActivePayload;
        if (active is null || DateTime.UtcNow > active.EndUtc) return "Şu anda aktif bir sınav yok.";

        string? error = _session.VerifyCode(me.StudentId, code);
        if (error is not null)
        {
            await _logger.LogAsync("BADCODE", $"Öğrenci={me.StudentId} ({me.StudentName}) IP={ClientIp} Sınav={active.ExamId}");
            return error;
        }

        await _logger.LogAsync("JOIN", $"Öğrenci={me.StudentId} ({me.StudentName}) IP={ClientIp} Sınav={active.ExamId}");
        await Clients.Caller.SendAsync(HubEvents.ReceiveExam, active);
        return "";
    }

    // ---------- Eğitmen arayüzü bağlanınca çağırır ----------
    public async Task RegisterInstructor()
    {
        // Öğrenciler eğitmen grubuna girip canlı sonuçları izleyemesin
        if (!Context.User!.IsInRole("Instructor"))
            throw new HubException("Yetkisiz.");

        await Groups.AddToGroupAsync(Context.ConnectionId, InstructorsGroup);
        await Clients.Caller.SendAsync(HubEvents.StudentListChanged, _session.GetStudents());
    }

    public async Task<SubmitResultDto> SubmitExam(SubmitExamDto dto)
    {
        var now = DateTime.UtcNow;
                                        //GÜVENLİK KONTROLÜ
        // "Sen kimsin?" Sunucu öğrencinin kim olduğunu bağlantısından biliyor. 
        //Öğrenci kendi numarasını göndermiyor, bu yüzden başkası adına cevap gönderemez.
        var me = _session.GetStudent(Context.ConnectionId);
        if (me is null)
        {
            await _logger.LogAsync("REJECTED", $"Kayıtsız bağlantı IP={ClientIp} Sınav={dto.ExamId}");
            return new SubmitResultDto(false, "Önce giriş yapmalısınız.");
        }

        //sınav kodunu girmeyen öğrencinin cevabı kabul edilmez.
        if (!_session.IsVerified(me.StudentId))
        {
            await _logger.LogAsync("REJECTED", $"Öğrenci={me.StudentId} Sınav={dto.ExamId} IP={ClientIp} Sebep=Sınav kodu girilmedi");
            return new SubmitResultDto(false, "Sınav kodunu girmeden cevap gönderemezsiniz.");
        }
        //"Süre bitti mi?" Süre dolmuşsa ya da sınav aktif değilse reddediliyor.
        if (!_session.IsSubmissionAllowed(dto.ExamId, now, out var reason))
        {
            await _logger.LogAsync("REJECTED", $"Öğrenci={me.StudentId} Sınav={dto.ExamId} IP={ClientIp} Sebep={reason}");
            return new SubmitResultDto(false, reason);
        }
        //Reddedilen her gönderim log dosyasına REJECTED diye yazılıyor
        try
        {
            //Cevaplar GradingService'e gidiyor. O şu üç şeyi yapıyor:
            //Çoktan seçmeli ve klasik soruları hemen puanlıyor
            //Kod cevabını puanlamadan, "bekliyor" diye kaydediyor.
            //Geriye codePending dönüyor: "Bu kâğıtta kod sorusu var mı?" sorusunun cevabı (True/false).
            var (sub, result, codePending) = await _grading.GradeAndSave(dto, me.StudentId, me.StudentName, ClientIp);
            await _logger.LogAsync("SUBMIT",
                $"Öğrenci={me.StudentId} ({me.StudentName}) Sınav={dto.ExamId} IP={ClientIp} Puan={result.TotalScore}/{result.MaxScore} KayıtId={sub.Id}" +
                (codePending ? " KodDegerlendirmesi=Bekliyor" : ""));

            // Eğitmen ekranı canlı güncellensin
            await Clients.Group(InstructorsGroup).SendAsync(HubEvents.SubmissionReceived,
                new SubmissionNoticeDto(me.StudentId, me.StudentName, dto.ExamId, result.TotalScore, result.MaxScore, sub.SubmittedAt));


            if (codePending)  //KOD SORUSU VARSA
            {
                //gönderimin numarası (sub.Id) kuyruğa ekleniyor ve öğrenciye hemen cevap dönülüyor.

                _codeQueue.Enqueue(sub.Id);
                return new SubmitResultDto(true,
                    "Cevaplarınız alındı. Kod sorularınız değerlendiriliyor; toplam puanınız birkaç dakika içinde kesinleşecek.");
            }

            return new SubmitResultDto(true, "Cevaplarınız alındı.", result.TotalScore, result.MaxScore);
        }
        //Aynı öğrenci aynı sınavı ikinci kez gönderirse GradingService hata fırlatıyor ve burada yakalanıyor.
        // Öğrenci aynı sınavı iki kez gönderemiyor.
        catch (InvalidOperationException ex) // ör. ikinci gönderim
        {
            await _logger.LogAsync("REJECTED", $"Öğrenci={me.StudentId} Sınav={dto.ExamId} Sebep={ex.Message}");
            return new SubmitResultDto(false, ex.Message);
        }
    }

    // Öğrencinin kodunu derler ve SADECE örnek testlerle çalıştırır. Puanı etkilemez.
    // Gizli testler burada çalıştırılmaz: öğrenci deneme yanılmayla gizli testleri tahmin edemesin.
    // SignalR aynı bağlantıdan gelen çağrıları sırayla işlediği için bir öğrenci aynı anda tek derleme yapabilir.
    public async Task<CodeRunReportDto> RunCode(int questionId, string code)
    {
        var me = _session.GetStudent(Context.ConnectionId)
                 ?? throw new HubException("Önce giriş yapmalısınız.");

        StudentExamDto? active = _session.ActivePayload;
        if (active is null || DateTime.UtcNow > active.EndUtc)
            throw new HubException("Şu anda aktif bir sınav yok.");
        if (!_session.IsVerified(me.StudentId))
            throw new HubException("Önce sınav kodunu girmelisiniz.");

        StudentQuestionDto? question = active.Questions.FirstOrDefault(q => q.Id == questionId);
        if (question is null || question.Type != QuestionType.Code)
            throw new HubException("Bu soru aktif sınavda bir kod sorusu değil.");

        IEnumerable<TestInput> samples = (question.SampleTests ?? new List<SampleTestDto>())
            .Select(t => new TestInput(t.OrderNo, t.Input, t.ExpectedOutput, IsSample: true));

        return await _testRunner.CompileAndTestAsync(code ?? "", samples, Context.ConnectionAborted);
    }

    // ---------- Kopma yönetimi ----------
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var s = _session.RemoveStudent(Context.ConnectionId);
        if (s is not null)
        {
            await _logger.LogAsync("DISCONN", $"Öğrenci={s.StudentId} ({s.StudentName}) IP={s.Ip} Hata={exception?.Message ?? "-"}");
            await Clients.Group(InstructorsGroup).SendAsync(HubEvents.StudentListChanged, _session.GetStudents());
        }
        await base.OnDisconnectedAsync(exception);
    }
}
