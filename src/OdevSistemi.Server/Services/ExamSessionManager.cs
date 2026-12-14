using System.Collections.Concurrent;
using OdevSistemi.Shared.Contracts;

namespace OdevSistemi.Server.Services;

/// <summary>
/// Bellekte tutulan durum: kim bağlı, hangi sınav aktif, bitiş saati ne.
/// Singleton: tüm bağlantılar aynı nesneyi görür. 40 öğrenci aynı anda
/// bağlanıp kopabileceği için ConcurrentDictionary + lock kullanılır.
/// </summary>
public class ExamSessionManager
{
    /// <summary>Ağ gecikmesi toleransı (sn). Paket yoldayken süre dolarsa haksızlık olmasın diye.</summary>
    public const int NetworkToleranceSeconds = 2;

    /// <summary>Eğitmen "Sınavı Bitir"e basınca öğrencilerin otomatik gönderimi için tanınan ek süre (sn).</summary>
    public const int StopGraceSeconds = 15;

    /// <summary>Final (sınav kodu): bir öğrencinin en fazla kaç kez yanlış kod girebileceği.</summary>
    public const int MaxCodeAttempts = 5;

    private readonly ConcurrentDictionary<string, ConnectedStudentDto> _students = new();
    private readonly object _lock = new();

    public int? ActiveExamId { get; private set; }
    public DateTime? EndUtc { get; private set; }
    public StudentExamDto? ActivePayload { get; private set; } // geç bağlanan öğrenciye tekrar göndermek için

    // ---- Final: sınav kodu ----
    // Sınav başlatılınca sunucu 6 haneli rastgele bir kod üretir, eğitmen ekranında gösterilir.
    // Öğrenci bu kodu girmeden sorular ona gönderilmez, cevap da kabul edilmez.
    public string? AccessCode { get; private set; }
    private readonly HashSet<int> _verifiedStudents = new();          // kodu doğru giren öğrenciler (StudentId)
    private readonly Dictionary<int, int> _wrongAttempts = new();     // StudentId -> yanlış deneme sayısı

    // ---- Bağlantı yönetimi ----
    public void AddStudent(ConnectedStudentDto s) => _students[s.ConnectionId] = s;

    public ConnectedStudentDto? GetStudent(string connectionId)
        => _students.TryGetValue(connectionId, out var s) ? s : null;

    public ConnectedStudentDto? RemoveStudent(string connectionId)
        => _students.TryRemove(connectionId, out var s) ? s : null;

    public IReadOnlyList<ConnectedStudentDto> GetStudents()
        => _students.Values.OrderBy(s => s.StudentName).ToList();

    // ---- Sınav durumu ----
    public void StartExam(StudentExamDto payload, string accessCode)
    {
        lock (_lock)
        {
            ActiveExamId = payload.ExamId;
            EndUtc = payload.EndUtc;
            ActivePayload = payload;
            AccessCode = accessCode;
            _verifiedStudents.Clear();
            _wrongAttempts.Clear();
        }
    }

    /// <summary>
    /// Eğitmen sınavı bitirdi. Yeni giriş ve kod denemesi kabul edilmez, ama öğrencilerin
    /// otomatik gönderdiği cevaplar yolda olabileceği için StopGraceSeconds kadar daha kabul edilir.
    /// (Önceden burada her şey hemen siliniyordu ve "Sınavı Bitir" sonrası cevaplar reddediliyordu.)
    /// </summary>
    public void StopExam()
    {
        lock (_lock)
        {
            ActivePayload = null;
            AccessCode = null;
            if (ActiveExamId is not null)
            {
                DateTime graceEnd = DateTime.UtcNow.AddSeconds(StopGraceSeconds);
                if (EndUtc is null || EndUtc > graceEnd) EndUtc = graceEnd;
            }
        }
    }

    /// <summary>Öğrencinin girdiği sınav kodunu kontrol eder. Doğruysa null, yanlışsa hata mesajı döner.</summary>
    public string? VerifyCode(int studentId, string? code)
    {
        lock (_lock)
        {
            if (ActivePayload is null || AccessCode is null) return "Şu anda aktif bir sınav yok.";
            if (_verifiedStudents.Contains(studentId)) return null;   // daha önce doğru girmiş

            int wrong = _wrongAttempts.GetValueOrDefault(studentId);
            if (wrong >= MaxCodeAttempts) return "Çok fazla hatalı deneme yaptın. Eğitmenine haber ver.";

            if ((code ?? "").Trim() == AccessCode)
            {
                _verifiedStudents.Add(studentId);
                return null;
            }

            _wrongAttempts[studentId] = wrong + 1;
            int left = MaxCodeAttempts - (wrong + 1);
            return left > 0
                ? $"Sınav kodu hatalı. {left} deneme hakkın kaldı."
                : "Çok fazla hatalı deneme yaptın. Eğitmenine haber ver.";
        }
    }

    /// <summary>Öğrenci bu sınavın kodunu doğru girdi mi?</summary>
    public bool IsVerified(int studentId)
    {
        lock (_lock) { return _verifiedStudents.Contains(studentId); }
    }

    /// <summary>Süre bittiyse gönderim kabul edilmez (Hedef 10).</summary>
    public bool IsSubmissionAllowed(int examId, DateTime nowUtc, out string reason)
    {
        lock (_lock)
        {
            if (ActiveExamId != examId) { reason = "Bu sınav aktif değil."; return false; }
            if (EndUtc is null || nowUtc > EndUtc.Value.AddSeconds(NetworkToleranceSeconds))
            { reason = "Sınav süresi doldu, gönderim kabul edilmedi."; return false; }
            reason = "";
            return true;
        }
    }
}
