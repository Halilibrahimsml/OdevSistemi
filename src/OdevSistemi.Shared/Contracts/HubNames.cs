namespace OdevSistemi.Shared.Contracts;

/// <summary>
/// SignalR metot/olay adları. İstemciler string yazmak yerine bunları kullanır,
/// böylece yazım hatası derleme anında yakalanır.
/// Örnek (öğrenci): conn.On&lt;StudentExamDto&gt;(HubEvents.ReceiveExam, ...)
/// </summary>
public static class HubEvents      // Sunucu -> İstemci
{
    public const string ReceiveExam = "ReceiveExam";
    public const string ExamEnded = "ExamEnded";
    public const string StudentListChanged = "StudentListChanged";
    public const string SubmissionReceived = "SubmissionReceived";

    /// <summary>
    /// Final (sınav kodu): sınav başladı ama sorular henüz gönderilmedi. Parametre: (string examTitle).
    /// Öğrenci eğitmenin ekranındaki kodu girip HubMethods.JoinExam'i çağırmalı.
    /// </summary>
    public const string ExamCodeRequired = "ExamCodeRequired";
}

public static class HubMethods     // İstemci -> Sunucu
{
    public const string RegisterStudent = "RegisterStudent";
    public const string RegisterInstructor = "RegisterInstructor";
    public const string SubmitExam = "SubmitExam";

    /// <summary>
    /// Final: sınav sırasında "Derle ve Çalıştır". Parametreler: (int questionId, string code).
    /// Dönüş: CodeRunReportDto (derleme çıktısı + ÖRNEK testlerin sonuçları). Puanı etkilemez.
    /// </summary>
    public const string RunCode = "RunCode";

    /// <summary>
    /// Final (sınav kodu): öğrenci sınav kodunu gönderir. Parametre: (string code).
    /// Dönüş: "" ise kod doğru (sunucu ReceiveExam ile soruları yollar), dolu ise hata mesajı.
    /// </summary>
    public const string JoinExam = "JoinExam";
}

public static class ApiHeaders
{
    /// <summary>Geçici eğitmen koruması (Kişi 1'in JWT'si gelene kadar).</summary>
    public const string InstructorKey = "X-Instructor-Key";
}

