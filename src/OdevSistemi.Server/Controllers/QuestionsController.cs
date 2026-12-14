using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OdevSistemi.Server.Data;
using OdevSistemi.Server.Entities;
using OdevSistemi.Shared;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.Server.Controllers;

/// <summary>
/// Soru Bankası API'si (sadece eğitmen kullanabilir).
///   GET    /api/questions                    → tüm sorular (testleriyle)
///   GET    /api/questions?category=Diziler   → kategoriye göre
///   GET    /api/questions?search=dizi        → metinde arama
///   GET    /api/questions/categories         → kategori listesi
///   GET    /api/questions/5                  → tek soru
///   POST   /api/questions                    → yeni soru (çoktan seçmeli, klasik veya kod)
///   PUT    /api/questions/5                  → soruyu güncelle
///   DELETE /api/questions/5                  → soruyu sil (testleri de silinir)
/// </summary>
[ApiController]
[Route("api/questions")]
[Authorize(Roles = nameof(UserRole.Instructor))]
public class QuestionsController : ControllerBase
{
    private const int MaxTestCases = 50;

    private readonly AppDbContext _db;

    public QuestionsController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<List<QuestionDto>>> GetAll([FromQuery] string? category, [FromQuery] string? search)
    {
         IQueryable<Question> query = _db.Questions
            .Where(q => !q.IsDeleted)   // silinmiş (arşivlenmiş) sorular görünmesin
            .AsNoTracking()
            .Include(q => q.TestCases);   // Final: testleri de getir

        if (!string.IsNullOrWhiteSpace(category))
            query = query.Where(q => q.Category == category);

        if (!string.IsNullOrWhiteSpace(search))
        {
            string pattern = $"%{search.Trim()}%";
            query = query.Where(q => EF.Functions.Like(q.Text, pattern));
        }

        List<Question> questions = await query.OrderBy(q => q.Category).ThenBy(q => q.Id).ToListAsync();
        return questions.Select(ToDto).ToList();
    }

    [HttpGet("categories")]
    public async Task<ActionResult<List<string>>> GetCategories()
    {
        return await _db.Questions
            .Where(q => !q.IsDeleted)
            .Select(q => q.Category)
            .Distinct()
            .OrderBy(c => c)
            .ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<QuestionDto>> GetById(int id)
    {
        Question? question = await _db.Questions
            .AsNoTracking()
            .Include(q => q.TestCases)
            .FirstOrDefaultAsync(q => q.Id == id);

        if (question is null)
            return NotFound(new { message = "Soru bulunamadı." });

        return ToDto(question);
    }

    [HttpPost]
    public async Task<ActionResult<QuestionDto>> Create(QuestionSaveRequest request)
    {
        string? error = Validate(request);
        if (error is not null)
            return BadRequest(new { message = error });

        var question = new Question();
        Apply(question, request);

        _db.Questions.Add(question);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = question.Id }, ToDto(question));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<QuestionDto>> Update(int id, QuestionSaveRequest request)
    {
        // Eski testleri de yüklüyoruz ki güncellemede silinebilsinler.
        Question? question = await _db.Questions
            .Include(q => q.TestCases)
            .FirstOrDefaultAsync(q => q.Id == id);

        if (question is null)
            return NotFound(new { message = "Soru bulunamadı." });

        // Final: Başlamış bir sınavda kullanılan soru değiştirilirse sonuçlar tutarsız olur.
        bool usedInStartedExam = await _db.ExamQuestions
            .AnyAsync(eq => eq.QuestionId == id && eq.Exam!.StartedAt != null);
        if (usedInStartedExam)
            return Conflict(new { message = "Bu soru başlatılmış bir sınavda kullanıldı, değiştirilemez. Gerekirse yeni bir soru olarak ekleyin." });

        string? error = Validate(request);
        if (error is not null)
            return BadRequest(new { message = error });

        Apply(question, request);
        await _db.SaveChangesAsync();

        return ToDto(question);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        Question? question = await _db.Questions.FindAsync(id);
        if (question is null)
            return NotFound(new { message = "Soru bulunamadı." });

        // Bir sınavda kullanılan soru silinemez, yoksa o sınav bozulur.
        bool usedInExam = await _db.ExamQuestions.AnyAsync(eq => eq.QuestionId == id);
                if (usedInExam)
        {
            // Sınavda kullanılmış soru tamamen silinmez, arşivlenir: bankadan kaybolur, eski sonuçlar bozulmaz.
            question.IsDeleted = true;
            await _db.SaveChangesAsync();
            return NoContent();
        }

        _db.Questions.Remove(question);   // test senaryoları Cascade ile otomatik silinir
        await _db.SaveChangesAsync();
        return NoContent();
    }

    // ---------------- yardımcı metodlar ----------------

    /// <summary>Gelen soru bilgisini kontrol eder. Sorun yoksa null, varsa hata mesajı döner.</summary>
    private static string? Validate(QuestionSaveRequest r)
    {
        if (!Enum.IsDefined(r.Type)) return "Geçersiz soru tipi.";
        if (string.IsNullOrWhiteSpace(r.Text)) return "Soru metni boş olamaz.";
        if (string.IsNullOrWhiteSpace(r.Category)) return "Kategori boş olamaz.";
        if (r.DefaultPoints <= 0) return "Puan 0'dan büyük olmalı.";

        switch (r.Type)
        {
            case QuestionType.MultipleChoice:
            {
                List<string> options = (r.Options ?? new()).Select(o => o?.Trim() ?? "").ToList();

                if (options.Count < 2) return "Çoktan seçmeli soruda en az 2 şık olmalı.";
                if (options.Count > 6) return "En fazla 6 şık girilebilir.";
                if (options.Any(o => o.Length == 0)) return "Şıklar boş bırakılamaz.";

                if (!int.TryParse(r.CorrectAnswer, out int index) || index < 0 || index >= options.Count)
                    return $"Doğru cevap 0 ile {options.Count - 1} arasında bir şık numarası olmalı (0 = A, 1 = B ...).";
                break;
            }

            case QuestionType.Classic:
                if (string.IsNullOrWhiteSpace(r.CorrectAnswer))
                    return "Klasik soru için cevap anahtarı girilmeli.";
                break;

            case QuestionType.Code:
            {
                List<TestCaseSaveRequest> tests = r.TestCases ?? new();

                if (tests.Count == 0) return "Kod sorusu için en az 1 test senaryosu girilmeli.";
                if (tests.Count > MaxTestCases) return $"En fazla {MaxTestCases} test senaryosu girilebilir.";

                for (int i = 0; i < tests.Count; i++)
                {
                    if (tests[i] is null || string.IsNullOrWhiteSpace(tests[i].ExpectedOutput))
                        return $"{i + 1}. testin beklenen çıktısı boş olamaz.";
                }

                if (!Enum.IsDefined(r.ExpectedTimeComplexity) || r.ExpectedTimeComplexity == ComplexityClass.Unknown)
                    return "Beklenen zaman karmaşıklığı seçilmeli.";
                if (!Enum.IsDefined(r.ExpectedSpaceComplexity) || r.ExpectedSpaceComplexity == ComplexityClass.Unknown)
                    return "Beklenen bellek karmaşıklığı seçilmeli.";
                if (!Enum.IsDefined(r.ComplexityInput))
                    return "Geçersiz girdi türü.";

                if (r.TestWeight < 0 || r.ComplexityWeight < 0 || r.TestWeight + r.ComplexityWeight != 100)
                    return "Test ve karmaşıklık ağırlıklarının toplamı 100 olmalı (ör. 70 + 30).";
                break;
            }
        }

        return null;
    }

    /// <summary>İstekteki bilgileri soru nesnesine kopyalar.</summary>
    private static void Apply(Question q, QuestionSaveRequest r)
    {
        q.Type = r.Type;
        q.Category = r.Category.Trim();
        q.Text = r.Text.Trim();
        q.DefaultPoints = r.DefaultPoints;

        // Önce tipe özel alanları sıfırla (ör. kod sorusu klasiğe çevrilirse eski testler silinsin).
        q.Options = new List<string>();
        q.CorrectAnswer = "";
        q.StarterCode = "";
        q.ExpectedTimeComplexity = ComplexityClass.Unknown;
        q.ExpectedSpaceComplexity = ComplexityClass.Unknown;
        q.ComplexityInput = ComplexityInputKind.Number;
        q.TestWeight = 70;
        q.ComplexityWeight = 30;
        q.TestCases.Clear();   // EF Core, listeden çıkarılan testleri veritabanından siler

        switch (r.Type)
        {
            case QuestionType.MultipleChoice:
                q.Options = (r.Options ?? new()).Select(o => o.Trim()).ToList();
                q.CorrectAnswer = r.CorrectAnswer.Trim();
                break;

            case QuestionType.Classic:
                // Kabul edilen cevaplar "|" ile ayrılır: "printf | printf()" → "printf|printf()"
                q.CorrectAnswer = string.Join("|",
                    r.CorrectAnswer.Split('|').Select(s => s.Trim()).Where(s => s.Length > 0));
                break;

            case QuestionType.Code:
                q.StarterCode = r.StarterCode ?? "";
                q.ExpectedTimeComplexity = r.ExpectedTimeComplexity;
                q.ExpectedSpaceComplexity = r.ExpectedSpaceComplexity;
                q.ComplexityInput = r.ComplexityInput;
                q.TestWeight = r.TestWeight;
                q.ComplexityWeight = r.ComplexityWeight;

                int order = 1;
                foreach (TestCaseSaveRequest t in r.TestCases)
                {
                    q.TestCases.Add(new TestCase
                    {
                        OrderNo = order++,
                        // Windows satır sonlarını (\r\n) tek tipe (\n) çeviriyoruz ki karşılaştırma tutarlı olsun.
                        Input = (t.Input ?? "").Replace("\r\n", "\n"),
                        ExpectedOutput = t.ExpectedOutput.Replace("\r\n", "\n").TrimEnd(),
                        IsSample = t.IsSample
                    });
                }
                break;
        }
    }

    private static QuestionDto ToDto(Question q) => new()
    {
        Id = q.Id,
        Type = q.Type,
        Category = q.Category,
        Text = q.Text,
        Options = q.Options.ToList(),
        CorrectAnswer = q.CorrectAnswer,
        DefaultPoints = q.DefaultPoints,
        StarterCode = q.StarterCode,
        ExpectedTimeComplexity = q.ExpectedTimeComplexity,
        ExpectedSpaceComplexity = q.ExpectedSpaceComplexity,
        ComplexityInput = q.ComplexityInput,
        TestWeight = q.TestWeight,
        ComplexityWeight = q.ComplexityWeight,
        TestCases = q.TestCases
            .OrderBy(t => t.OrderNo)
            .Select(t => new TestCaseDto
            {
                Id = t.Id,
                OrderNo = t.OrderNo,
                Input = t.Input,
                ExpectedOutput = t.ExpectedOutput,
                IsSample = t.IsSample
            })
            .ToList()
    };
}