using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OdevSistemi.Server.Data;
using OdevSistemi.Server.Entities;
using OdevSistemi.Shared;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.Server.Controllers;

/// <summary>
/// Raporlama API'si.
///   GET /api/reports/exams/3                    → sınavın tam raporu (genel, sınıf, öğrenci, soru)
///   GET /api/reports/exams/3?className=1-A      → sadece bir sınıf
///   GET /api/reports/exams/3/students/7         → bir öğrencinin soru soru detayı
/// </summary>
[ApiController]
[Route("api/reports")]
[Authorize(Roles = nameof(UserRole.Instructor))]//Raporları sadece eğitmen görebiliyor
public class ReportsController : ControllerBase
{
    private const string NoClassName = "Sınıfsız";

    private readonly AppDbContext _db;

    public ReportsController(AppDbContext db) => _db = db;

    // =====================================================================
    // Sınav raporu
    // =====================================================================
    [HttpGet("exams/{examId:int}")]
    public async Task<ActionResult<ExamReportDto>> GetExamReport(int examId, [FromQuery] string? className)
    {
        Exam? exam = await LoadExamAsync(examId);
        if (exam is null)
            return NotFound(new { message = "Sınav bulunamadı." });

        List<Submission> submissions = await _db.Submissions
            .AsNoTracking()
            .Include(s => s.Student)
            .Include(s => s.Answers)
            .Where(s => s.ExamId == examId)
            .ToListAsync();

        List<AppUser> students = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Student)
            .ToListAsync();

        // İstenirse tek bir sınıfa göre filtrele.
        if (!string.IsNullOrWhiteSpace(className))
        {
            string wanted = className.Trim();
            students = students.Where(u => ClassOf(u) == wanted).ToList();
            submissions = submissions.Where(s => ClassOf(s.Student!) == wanted).ToList();
        }

        List<ExamQuestion> examQuestions = exam.Questions.OrderBy(eq => eq.OrderNo).ToList();
        HashSet<int> codeQuestionIds = examQuestions
            .Where(eq => eq.Question!.Type == QuestionType.Code)
            .Select(eq => eq.QuestionId)
            .ToHashSet();
        bool hasCode = codeQuestionIds.Count > 0;

        var report = new ExamReportDto
        {
            ExamId = exam.Id,
            Title = exam.Title,
            DurationMinutes = exam.DurationMinutes,
            StartedAt = exam.StartedAt,
            EndsAt = exam.EndsAt,
            QuestionCount = examQuestions.Count,
            MaxScore = examQuestions.Sum(eq => eq.Points),
            Overall = BuildSummary(submissions),
            Code = hasCode ? BuildCodeSummary(CodeAnswers(submissions, codeQuestionIds)) : null
        };

        // ---- Sınıf bazında ----
        IEnumerable<string> classNames = students.Select(ClassOf)
            .Union(submissions.Select(s => ClassOf(s.Student!)))
            .Distinct()
            .OrderBy(c => c);


        //Her sınıf için aynı özet ayrı ayrı çıkarılıyor.
        //Teslim etmeyenler: Sınıftaki bütün öğrencilerden teslim edenler çıkarılınca kalanlar teslim etmeyenler.
        foreach (string cls in classNames)
        {
            List<AppUser> classStudents = students.Where(u => ClassOf(u) == cls).ToList();
            List<Submission> classSubmissions = submissions.Where(s => ClassOf(s.Student!) == cls).ToList();
            HashSet<int> submittedIds = classSubmissions.Select(s => s.StudentId).ToHashSet();

            report.Classes.Add(new ClassReportDto
            {
                ClassName = cls,
                StudentCount = classStudents.Count,
                SubmittedCount = submittedIds.Count,
                Summary = BuildSummary(classSubmissions),
                Code = hasCode ? BuildCodeSummary(CodeAnswers(classSubmissions, codeQuestionIds)) : null,
                NotSubmitted = classStudents
                    .Where(u => !submittedIds.Contains(u.Id))
                    .OrderBy(u => u.Username)
                    .Select(u => $"{u.Username} {u.FullName}")
                    .ToList()
            });
        }

        // ---- Öğrenci bazında (puana göre sıralı) ----
        report.Students = submissions
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.Student!.Username)
            .Select(s => ToStudentRow(s, examQuestions.Count, codeQuestionIds))
            .ToList();

        // ---- Soru bazında ----
        List<SubmissionAnswer> allAnswers = submissions.SelectMany(s => s.Answers).ToList();
        foreach (ExamQuestion eq in examQuestions)
        {
            Question q = eq.Question!;
            List<SubmissionAnswer> answers = allAnswers.Where(a => a.QuestionId == eq.QuestionId).ToList();
            int correct = answers.Count(a => a.IsCorrect);
            bool isCode = q.Type == QuestionType.Code;

            report.Questions.Add(new QuestionReportDto
            {
                QuestionId = q.Id,
                OrderNo = eq.OrderNo,
                Type = q.Type,
                Text = Shorten(q.Text),
                Points = eq.Points,
                AnswerCount = answers.Count(a => !string.IsNullOrWhiteSpace(a.Answer)),
                CorrectCount = correct,
                CorrectRate = Percent(correct, answers.Count),
                AveragePoints = answers.Count > 0 ? Round(answers.Average(a => a.Points)) : null,
                ExpectedTimeComplexity = isCode ? q.ExpectedTimeComplexity : null,
                ExpectedSpaceComplexity = isCode ? q.ExpectedSpaceComplexity : null,
                Code = isCode ? BuildCodeSummary(answers) : null
            });
        }

        return report;
    }

    // =====================================================================
    // Bir öğrencinin soru soru detayı
    // =====================================================================
    [HttpGet("exams/{examId:int}/students/{studentId:int}")]
    public async Task<ActionResult<StudentExamReportDto>> GetStudentReport(int examId, int studentId)
    {
        Exam? exam = await LoadExamAsync(examId);
        if (exam is null)
            return NotFound(new { message = "Sınav bulunamadı." });

        Submission? submission = await _db.Submissions
            .AsNoTracking()
            .Include(s => s.Student)
            .Include(s => s.Answers)
            .FirstOrDefaultAsync(s => s.ExamId == examId && s.StudentId == studentId);

        if (submission is null)
            return NotFound(new { message = "Bu öğrencinin bu sınava gönderimi yok." });

        List<ExamQuestion> examQuestions = exam.Questions.OrderBy(eq => eq.OrderNo).ToList();
        HashSet<int> codeQuestionIds = examQuestions
            .Where(eq => eq.Question!.Type == QuestionType.Code)
            .Select(eq => eq.QuestionId)
            .ToHashSet();

        var result = new StudentExamReportDto
        {
            Student = ToStudentRow(submission, examQuestions.Count, codeQuestionIds)
        };

        foreach (ExamQuestion eq in examQuestions)
        {
            Question q = eq.Question!;
            SubmissionAnswer? a = submission.Answers.FirstOrDefault(x => x.QuestionId == eq.QuestionId);
            bool isCode = q.Type == QuestionType.Code;

            //Derleme + test + karmaşıklık tek ekranda
            //ölçülen O(n²), beklenen O(n) → × uygun değil
            result.Answers.Add(new StudentAnswerReportDto
            {
                QuestionId = q.Id,
                OrderNo = eq.OrderNo,
                Type = q.Type,
                Text = q.Text,
                MaxPoints = eq.Points,
                EarnedPoints = a?.Points ?? 0,
                Answer = a?.Answer ?? "",
                IsCorrect = a?.IsCorrect ?? false,
                CorrectAnswerText = CorrectAnswerText(q),
                CompileSuccess = a?.CompileSuccess,
                CompileOutput = a?.CompileOutput,
                PassedTests = a?.PassedTests,
                TotalTests = a?.TotalTests,
                ExpectedTimeComplexity = isCode ? q.ExpectedTimeComplexity : null,
                ExpectedSpaceComplexity = isCode ? q.ExpectedSpaceComplexity : null,
                MeasuredTimeComplexity = a?.MeasuredTimeComplexity,
                MeasuredSpaceComplexity = a?.MeasuredSpaceComplexity,
                TimeComplexityOk = a?.TimeComplexityOk,
                SpaceComplexityOk = a?.SpaceComplexityOk
            });
        }

        return result;
    }

    // =====================================================================
    // Yardımcı metodlar
    // =====================================================================

    /// <summary>Sınavı soruları ile birlikte getirir.</summary>
    private Task<Exam?> LoadExamAsync(int examId) =>
        _db.Exams
            .AsNoTracking()
            .Include(e => e.Questions).ThenInclude(eq => eq.Question)
            .FirstOrDefaultAsync(e => e.Id == examId);

    /// <summary>Sınıf adı boşsa "Sınıfsız" grubunda gösterilir.</summary>
    private static string ClassOf(AppUser u) =>
        string.IsNullOrWhiteSpace(u.ClassName) ? NoClassName : u.ClassName.Trim();

    /// <summary>Gönderimlerdeki kod sorusu cevaplarını toplar.</summary>
    private static List<SubmissionAnswer> CodeAnswers(IEnumerable<Submission> submissions, HashSet<int> codeQuestionIds) =>
        submissions.SelectMany(s => s.Answers).Where(a => codeQuestionIds.Contains(a.QuestionId)).ToList();

    /// <summary>Ortalama, en yüksek, en düşük puan ve başarı yüzdesi.</summary>
    private static ScoreSummaryDto BuildSummary(List<Submission> subs)
    {
        if (subs.Count == 0)
            return new ScoreSummaryDto();   // gönderim yoksa her şey boş (null)

        return new ScoreSummaryDto
        {
            SubmissionCount = subs.Count,
            AverageScore = Round(subs.Average(s => s.Score)),
            HighestScore = subs.Max(s => s.Score),
            LowestScore = subs.Min(s => s.Score),
            AverageSuccessPercent = Round(subs.Average(s => s.MaxScore > 0 ? s.Score * 100 / s.MaxScore : 0)),
            AverageCorrectCount = Round(subs.Average(s => s.CorrectCount))
        };
    }

    /// <summary>Kod sorusu cevaplarından derleme, test ve karmaşıklık oranlarını hesaplar.</summary>
    private static CodeSummaryDto BuildCodeSummary(List<SubmissionAnswer> a) => new()
    {
        CompileSuccessRate = Percent(a.Count(x => x.CompileSuccess == true), a.Count(x => x.CompileSuccess != null)),
        //CompileSuccessRate    = derlenen kod / toplam kod
        TestPassRate = Percent(a.Sum(x => x.PassedTests ?? 0), a.Sum(x => x.TotalTests ?? 0)),
        //TestPassRate          = geçen test / toplam test
        TimeComplexityOkRate = Percent(a.Count(x => x.TimeComplexityOk == true), a.Count(x => x.TimeComplexityOk != null)),
        //TimeComplexityOkRate  = zamanı uyan / toplam
        SpaceComplexityOkRate = Percent(a.Count(x => x.SpaceComplexityOk == true), a.Count(x => x.SpaceComplexityOk != null))
        //SpaceComplexityOkRate = belleği uyan / toplam
    };

    /// <summary>Bir gönderimi öğrenci rapor satırına çevirir.</summary>
    private static StudentReportDto ToStudentRow(Submission s, int questionCount, HashSet<int> codeQuestionIds)
    {
        List<SubmissionAnswer> code = s.Answers.Where(a => codeQuestionIds.Contains(a.QuestionId)).ToList();
        bool hasCode = codeQuestionIds.Count > 0;

        return new StudentReportDto
        {
            StudentId = s.StudentId,
            Username = s.Student!.Username,
            FullName = s.Student.FullName,
            ClassName = ClassOf(s.Student),
            Score = s.Score,
            MaxScore = s.MaxScore,
            SuccessPercent = s.MaxScore > 0 ? Round(s.Score * 100 / s.MaxScore) : 0,
            CorrectCount = s.CorrectCount,
            QuestionCount = questionCount,
            SubmittedAt = s.SubmittedAt,
            ClientIp = s.ClientIp,
            CodeQuestionCount = codeQuestionIds.Count,
            CodePassedTests = hasCode ? code.Sum(a => a.PassedTests ?? 0) : null,
            CodeTotalTests = hasCode ? code.Sum(a => a.TotalTests ?? 0) : null,
            TimeComplexityOkCount = hasCode ? code.Count(a => a.TimeComplexityOk == true) : null,
            SpaceComplexityOkCount = hasCode ? code.Count(a => a.SpaceComplexityOk == true) : null
        };
    }

    /// <summary>Doğru cevabı okunur hale getirir: ÇS "B) O(log n)", klasik "printf / printf()".</summary>
    private static string CorrectAnswerText(Question q)
    {
        if (q.Type == QuestionType.MultipleChoice)
        {
            if (int.TryParse(q.CorrectAnswer, out int i) && i >= 0 && i < q.Options.Count)
                return $"{(char)('A' + i)}) {q.Options[i]}";
            return "";
        }
        if (q.Type == QuestionType.Classic)
            return q.CorrectAnswer.Replace("|", " / ");
        return "";   // kod sorusunun tek bir "doğru cevabı" yok, testlerle değerlendiriliyor
    }

    /// <summary>Yüzde hesaplar. Bölen 0 ise null döner (ör. henüz gönderim yoksa).</summary>
    private static double? Percent(int part, int total) =>
        total == 0 ? null : Round(part * 100.0 / total);

    private static double Round(double value) => Math.Round(value, 1);

    private static string Shorten(string text) =>
        text.Length > 100 ? text[..100] + "…" : text;
}