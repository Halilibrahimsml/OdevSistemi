using Microsoft.EntityFrameworkCore;
using OdevSistemi.Server.Entities;
using OdevSistemi.Server.Services;
using OdevSistemi.Shared;

namespace OdevSistemi.Server.Data;

/// <summary>Veritabanı boşsa başlangıç hesaplarını ve örnek soruları ekler.</summary>
public static class DbSeeder
{
    /// <param name="demoData">true ise örnek bitmiş sınav ve örnek gönderimler de eklenir (appsettings: "SeedDemoData").</param>
    public static void Seed(AppDbContext db, bool demoData = false)
    {
        SeedUsers(db);
        SeedQuestions(db);
        SeedCodeQuestions(db);     // Final: örnek kod soruları
        if (demoData)
            SeedDemoData(db);      // Final: rapor ekranını denemek için örnek gönderimler
    }

    private static void SeedUsers(AppDbContext db)
    {
        if (db.Users.Any())
            return;

        db.Users.AddRange(
            new AppUser { Username = "admin", PasswordHash = PasswordHasher.Hash("admin123"), FullName = "Eğitmen (Yönetici)", Role = UserRole.Instructor },
            new AppUser { Username = "230229035", PasswordHash = PasswordHasher.Hash("1234"), FullName = "Halil İbrahim Şamlı", Role = UserRole.Student, ClassName = "Yazılım-3.sınıf" },
            new AppUser { Username = "230229060", PasswordHash = PasswordHasher.Hash("1234"), FullName = "Arda Kundak", Role = UserRole.Student, ClassName = "Yazılım-3.sınıf" },
            new AppUser { Username = "260229090", PasswordHash = PasswordHasher.Hash("1234"), FullName = "Şevval Bayrak", Role = UserRole.Student, ClassName = "Yazılım-4.sınıf" },
            new AppUser { Username = "240229065", PasswordHash = PasswordHasher.Hash("1234"), FullName = "Berivan Yıldırım", Role = UserRole.Student, ClassName = "Yazılım-3.sınıf" });

        db.SaveChanges();
    }

    private static void SeedQuestions(AppDbContext db)
    {
        if (db.Questions.Any())
            return;

        db.Questions.AddRange(
            new Question
            {
                Type = QuestionType.MultipleChoice,
                Category = "C Temelleri",
                Text = "C dilinde bir değişkenin bellekte kapladığı bayt sayısını öğrenmek için hangi operatör kullanılır?",
                Options = ["sizeof", "typeof", "lengthof", "memsize"],
                CorrectAnswer = "0"
            },
            new Question
            {
                Type = QuestionType.MultipleChoice,
                Category = "Karmaşıklık",
                Text = "Sıralı bir dizide ikili arama (binary search) algoritmasının en kötü durum zaman karmaşıklığı nedir?",
                Options = ["O(1)", "O(log n)", "O(n)", "O(n log n)"],
                CorrectAnswer = "1"
            },
            new Question
            {
                Type = QuestionType.MultipleChoice,
                Category = "Diziler",
                Text = "int dizi[10]; tanımında dizinin son elemanının indisi kaçtır?",
                Options = ["10", "9", "11", "0"],
                CorrectAnswer = "1"
            },
            new Question
            {
                Type = QuestionType.Classic,
                Category = "C Temelleri",
                Text = "C dilinde standart çıktıya biçimlendirilmiş yazı yazdıran fonksiyonun adı nedir?",
                CorrectAnswer = "printf|printf()"
            });

        db.SaveChanges();
    }

    // =====================================================================
    // ===== Final: örnek kod soruları =====
    // =====================================================================
    private static void SeedCodeQuestions(AppDbContext db)
    {
        if (db.Questions.Any(q => q.Type == QuestionType.Code))
            return;   // zaten kod sorusu varsa ekleme

        db.Questions.AddRange(
            new Question
            {
                Type = QuestionType.Code,
                Category = "Döngüler",
                Text = "Klavyeden bir n sayısı okuyup 1'den n'e kadar olan sayıların toplamını ekrana yazdıran C programını yazınız.",
                DefaultPoints = 40,
                StarterCode = "#include <stdio.h>\n\nint main() {\n    int n;\n    scanf(\"%d\", &n);\n    // kodunuzu buraya yazın\n    return 0;\n}\n",
                ExpectedTimeComplexity = ComplexityClass.ON,      // O(n): döngüyle toplama
                ExpectedSpaceComplexity = ComplexityClass.O1,     // O(1): sadece birkaç değişken
                ComplexityInput = ComplexityInputKind.Number,     // ölçümde programa sadece n verilir
                TestWeight = 70,
                ComplexityWeight = 30,
                TestCases =
                [
                    new TestCase { OrderNo = 1, Input = "5",   ExpectedOutput = "15",   IsSample = true },
                    new TestCase { OrderNo = 2, Input = "10",  ExpectedOutput = "55" },
                    new TestCase { OrderNo = 3, Input = "1",   ExpectedOutput = "1" },
                    new TestCase { OrderNo = 4, Input = "100", ExpectedOutput = "5050" }
                ]
            },
            new Question
            {
                Type = QuestionType.Code,
                Category = "Diziler",
                Text = "Önce eleman sayısı n'i, ardından n tane tam sayıyı okuyup dizideki en büyük elemanı ekrana yazdıran C programını yazınız.",
                DefaultPoints = 40,
                StarterCode = "#include <stdio.h>\n\nint main() {\n    int n;\n    scanf(\"%d\", &n);\n    // n tane sayıyı okuyup en büyüğünü bulun\n    return 0;\n}\n",
                ExpectedTimeComplexity = ComplexityClass.ON,      // O(n): diziyi bir kez gezmek yeterli
                ExpectedSpaceComplexity = ComplexityClass.ON,     // O(n): dizi bellekte tutuluyor
                ComplexityInput = ComplexityInputKind.Array,      // ölçümde önce n, sonra n tane sayı verilir
                TestWeight = 70,
                ComplexityWeight = 30,
                TestCases =
                [
                    new TestCase { OrderNo = 1, Input = "5\n3 9 1 7 4", ExpectedOutput = "9",  IsSample = true },
                    new TestCase { OrderNo = 2, Input = "3\n-5 -2 -8",  ExpectedOutput = "-2" },
                    new TestCase { OrderNo = 3, Input = "1\n42",        ExpectedOutput = "42" }
                ]
            });

        db.SaveChanges();
    }

    // =====================================================================
    // ===== Final: demo veriler (rapor ve sonuç ekranını denemek için) =====
    // Gerçek gönderimler Arda'nın derleme motoru hazır olunca oluşacak.
    // =====================================================================
    private const string DemoExamTitle = "[DEMO] Final Örnek Sınavı";

    /// <summary>Örnek bir kod cevabının sonucu: derlendi mi, kaç test geçti, ölçülen karmaşıklıklar.</summary>
    private record DemoCodeResult(bool Compiled, int Passed, ComplexityClass Time, ComplexityClass Space);

    private static void SeedDemoData(AppDbContext db)
    {
        if (db.Exams.Any(e => e.Title == DemoExamTitle))
            return;   // demo zaten eklenmiş

        Question? mc = db.Questions.Where(q => q.Type == QuestionType.MultipleChoice).OrderBy(q => q.Id).FirstOrDefault();
        Question? classic = db.Questions.Where(q => q.Type == QuestionType.Classic).OrderBy(q => q.Id).FirstOrDefault();
        List<Question> code = db.Questions
            .Include(q => q.TestCases)
            .Where(q => q.Type == QuestionType.Code)
            .OrderBy(q => q.Id)
            .Take(2)
            .ToList();
        List<AppUser> students = db.Users.Where(u => u.Role == UserRole.Student).OrderBy(u => u.Id).ToList();

        if (mc is null || classic is null || code.Count < 2 || students.Count == 0)
            return;   // gerekli sorular/öğrenciler yoksa demo eklenmez

        // 2 saat önce başlamış, 30 dakika sürmüş (yani bitmiş) bir sınav
        DateTime start = DateTime.UtcNow.AddHours(-2);
        var exam = new Exam
        {
            Title = DemoExamTitle,
            DurationMinutes = 30,
            StartedAt = start,
            EndsAt = start.AddMinutes(30),
            Questions =
            [
                new ExamQuestion { QuestionId = mc.Id,      OrderNo = 1, Points = 10 },
                new ExamQuestion { QuestionId = classic.Id, OrderNo = 2, Points = 10 },
                new ExamQuestion { QuestionId = code[0].Id, OrderNo = 3, Points = 40 },
                new ExamQuestion { QuestionId = code[1].Id, OrderNo = 4, Points = 40 }
            ]
        };
        db.Exams.Add(exam);
        db.SaveChanges();   // exam.Id oluşsun

        // 3 farklı öğrenci profili: iyi, orta, zayıf
        var profiles = new[]
        {
            (Mc: true,  Classic: true,  Code1: new DemoCodeResult(true,  4, ComplexityClass.ON,      ComplexityClass.O1),
                                        Code2: new DemoCodeResult(true,  3, ComplexityClass.ON,      ComplexityClass.ON)),
            (Mc: false, Classic: true,  Code1: new DemoCodeResult(true,  4, ComplexityClass.ON2,     ComplexityClass.O1),
                                        Code2: new DemoCodeResult(true,  2, ComplexityClass.ON,      ComplexityClass.ON)),
            (Mc: true,  Classic: false, Code1: new DemoCodeResult(false, 0, ComplexityClass.Unknown, ComplexityClass.Unknown),
                                        Code2: new DemoCodeResult(true,  1, ComplexityClass.ON2,     ComplexityClass.ON))
        };

        // Son öğrenci "gönderim yapmayan" olarak kalsın (raporda bu liste de görünsün).
        int count = Math.Min(profiles.Length, students.Count > 1 ? students.Count - 1 : students.Count);

        for (int i = 0; i < count; i++)
        {
            var p = profiles[i];
            var answers = new List<SubmissionAnswer>
            {
                new()
                {
                    QuestionId = mc.Id,
                    Answer = p.Mc ? mc.CorrectAnswer : WrongOption(mc),
                    IsCorrect = p.Mc,
                    Points = p.Mc ? 10 : 0
                },
                new()
                {
                    QuestionId = classic.Id,
                    Answer = p.Classic ? classic.CorrectAnswer.Split('|')[0] : "cout",
                    IsCorrect = p.Classic,
                    Points = p.Classic ? 10 : 0
                },
                DemoCodeAnswer(code[0], 40, p.Code1),
                DemoCodeAnswer(code[1], 40, p.Code2)
            };

            db.Submissions.Add(new Submission
            {
                ExamId = exam.Id,
                StudentId = students[i].Id,
                SubmittedAt = start.AddMinutes(20 + i * 3),
                ClientIp = $"192.168.1.{101 + i}",
                Answers = answers,
                MaxScore = 100,
                Score = Math.Round(answers.Sum(a => a.Points), 2),
                CorrectCount = answers.Count(a => a.IsCorrect)
            });
        }

        db.SaveChanges();
    }

    /// <summary>
    /// Örnek kod cevabı oluşturur. Puan = soru puanı × (test ağırlığı × geçen test oranı + karmaşıklık ağırlığı × karmaşıklık puanı).
    /// Karmaşıklık puanı: zaman uyuyorsa 0,5 + bellek uyuyorsa 0,5. (Asıl formülü Arda'nın motoru belirleyecek, bu sadece demo.)
    /// </summary>
    private static SubmissionAnswer DemoCodeAnswer(Question q, double points, DemoCodeResult r)
    {
        int total = q.TestCases.Count;
        int passed = Math.Min(r.Passed, total);

        // Ölçülen karmaşıklık beklenenden büyük değilse uyumlu say (enum küçükten büyüğe sıralı).
        bool timeOk = r.Compiled && r.Time != ComplexityClass.Unknown && r.Time <= q.ExpectedTimeComplexity;
        bool spaceOk = r.Compiled && r.Space != ComplexityClass.Unknown && r.Space <= q.ExpectedSpaceComplexity;

        double testPart = total == 0 ? 0 : (double)passed / total;
        double complexityPart = (timeOk ? 0.5 : 0) + (spaceOk ? 0.5 : 0);
        double earned = Math.Round(points * (q.TestWeight * testPart + q.ComplexityWeight * complexityPart) / 100.0, 2);

        return new SubmissionAnswer
        {
            QuestionId = q.Id,
            Answer = r.Compiled
                ? "#include <stdio.h>\n\nint main() {\n    /* örnek öğrenci kodu (demo) */\n    return 0;\n}\n"
                : "#include <stdio.h>\n\nint main() {\n    printf(\"merhaba\")\n}\n",
            IsCorrect = r.Compiled && passed == total && timeOk && spaceOk,
            Points = earned,
            CompileSuccess = r.Compiled,
            CompileOutput = r.Compiled ? null : "main.c:4:23: error: expected ';' before '}' token",
            PassedTests = passed,
            TotalTests = total,
            MeasuredTimeComplexity = r.Compiled ? r.Time : null,
            MeasuredSpaceComplexity = r.Compiled ? r.Space : null,
            TimeComplexityOk = r.Compiled ? timeOk : null,
            SpaceComplexityOk = r.Compiled ? spaceOk : null
        };
    }

    /// <summary>Çoktan seçmeli soru için yanlış bir şık numarası döndürür.</summary>
    private static string WrongOption(Question q)
    {
        int correct = int.TryParse(q.CorrectAnswer, out int c) ? c : 0;
        int count = Math.Max(q.Options.Count, 2);
        return ((correct + 1) % count).ToString();
    }
}