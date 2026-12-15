using System.Collections.Generic;
using System.Linq;
using OdevSistemi.Shared;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.InstructorUI.Models;

// ---------- /api/code/evaluate cevabı (alan adları sunucunun JSON'uyla aynı) ----------

public class KodDegerlendirmeYaniti
{
    public double MaxPoints { get; set; }
    public int TestWeight { get; set; }
    public int ComplexityWeight { get; set; }
    public string ExpectedTime { get; set; } = "";
    public string ExpectedSpace { get; set; } = "";
    public KodDegerlendirmeSonucu Result { get; set; } = new();
}

public class KodDegerlendirmeSonucu
{
    public bool Compiled { get; set; }
    public string CompileOutput { get; set; } = "";
    public int PassedTests { get; set; }
    public int TotalTests { get; set; }
    public List<TestCaseResultDto> Tests { get; set; } = new();
    public ComplexityReportDto? Complexity { get; set; }
    public bool TimeOk { get; set; }
    public bool SpaceOk { get; set; }
    public double Points { get; set; }
    public bool IsCorrect { get; set; }
}

// ---------- Rapor tablolarında gösterilecek satırlar ----------

public static class RaporBicim
{
    public static string Yuzde(double? deger) => deger is null ? "-" : $"%{deger:0.#}";
    public static string Sayi(double? deger) => deger is null ? "-" : $"{deger:0.##}";
    public static string Karmasiklik(ComplexityClass? c) => c is null ? "-" : c.Value.ToText();

    public static string TurAdi(QuestionType tur) => tur switch
    {
        QuestionType.MultipleChoice => "Çoktan Seçmeli",
        QuestionType.Classic => "Klasik",
        _ => "Kod (C)"
    };

    public static string Uygunluk(bool? uygun) => uygun switch
    {
        true => "✓ uygun",
        false => "✗ uygun değil",
        null => "ölçülmedi"
    };
}

public class OgrenciRaporSatiri
{
    public int OgrenciId { get; init; }
    public string No { get; init; } = "";
    public string AdSoyad { get; init; } = "";
    public string Sinif { get; init; } = "";
    public string Puan { get; init; } = "";
    public string Basari { get; init; } = "";
    public string Dogru { get; init; } = "";
    public string KodTestleri { get; init; } = "";
    public string ZamanUygun { get; init; } = "";
    public string BellekUygun { get; init; } = "";
    public string Teslim { get; init; } = "";

    public static OgrenciRaporSatiri Olustur(StudentReportDto s) => new()
    {
        OgrenciId = s.StudentId,
        No = s.Username,
        AdSoyad = s.FullName,
        Sinif = s.ClassName,
        Puan = $"{s.Score:0.##} / {s.MaxScore:0.##}",
        Basari = RaporBicim.Yuzde(s.SuccessPercent),
        Dogru = $"{s.CorrectCount} / {s.QuestionCount}",
        KodTestleri = s.CodeTotalTests is > 0 ? $"{s.CodePassedTests} / {s.CodeTotalTests}" : "-",
        ZamanUygun = s.CodeQuestionCount > 0 ? $"{s.TimeComplexityOkCount ?? 0} / {s.CodeQuestionCount}" : "-",
        BellekUygun = s.CodeQuestionCount > 0 ? $"{s.SpaceComplexityOkCount ?? 0} / {s.CodeQuestionCount}" : "-",
        Teslim = s.SubmittedAt.ToString("dd.MM.yyyy HH:mm:ss")
    };
}

public class SinifRaporSatiri
{
    public string Sinif { get; init; } = "";
    public string Teslim { get; init; } = "";
    public string Ortalama { get; init; } = "";
    public string Basari { get; init; } = "";
    public string EnYuksek { get; init; } = "";
    public string EnDusuk { get; init; } = "";
    public string KodTest { get; init; } = "";
    public string ZamanUygun { get; init; } = "";
    public string BellekUygun { get; init; } = "";
    public string TeslimEtmeyenler { get; init; } = "";

    public static SinifRaporSatiri Olustur(ClassReportDto c) => new()
    {
        Sinif = c.ClassName,
        Teslim = $"{c.SubmittedCount} / {c.StudentCount}",
        Ortalama = RaporBicim.Sayi(c.Summary.AverageScore),
        Basari = RaporBicim.Yuzde(c.Summary.AverageSuccessPercent),
        EnYuksek = RaporBicim.Sayi(c.Summary.HighestScore),
        EnDusuk = RaporBicim.Sayi(c.Summary.LowestScore),
        KodTest = RaporBicim.Yuzde(c.Code?.TestPassRate),
        ZamanUygun = RaporBicim.Yuzde(c.Code?.TimeComplexityOkRate),
        BellekUygun = RaporBicim.Yuzde(c.Code?.SpaceComplexityOkRate),
        TeslimEtmeyenler = c.NotSubmitted.Count == 0 ? "-" : string.Join(", ", c.NotSubmitted)
    };
}

public class SoruRaporSatiri
{
    public int No { get; init; }
    public string Tur { get; init; } = "";
    public string Metin { get; init; } = "";
    public string Puan { get; init; } = "";
    public string Dogru { get; init; } = "";
    public string DogruOrani { get; init; } = "";
    public string OrtalamaPuan { get; init; } = "";
    public string Beklenen { get; init; } = "";
    public string KodTest { get; init; } = "";
    public string ZamanUygun { get; init; } = "";
    public string BellekUygun { get; init; } = "";

    public static SoruRaporSatiri Olustur(QuestionReportDto q) => new()
    {
        No = q.OrderNo,
        Tur = RaporBicim.TurAdi(q.Type),
        Metin = q.Text,
        Puan = $"{q.Points:0.##}",
        Dogru = $"{q.CorrectCount} / {q.AnswerCount}",
        DogruOrani = RaporBicim.Yuzde(q.CorrectRate),
        OrtalamaPuan = RaporBicim.Sayi(q.AveragePoints),
        Beklenen = q.Type == QuestionType.Code
            ? $"Zaman {RaporBicim.Karmasiklik(q.ExpectedTimeComplexity)}, Bellek {RaporBicim.Karmasiklik(q.ExpectedSpaceComplexity)}"
            : "-",
        KodTest = RaporBicim.Yuzde(q.Code?.TestPassRate),
        ZamanUygun = RaporBicim.Yuzde(q.Code?.TimeComplexityOkRate),
        BellekUygun = RaporBicim.Yuzde(q.Code?.SpaceComplexityOkRate)
    };
}

// Öğrenci detay penceresindeki bir cevap kartı
public class CevapRaporSatiri
{
    public string Baslik { get; init; } = "";
    public string Metin { get; init; } = "";
    public string Sonuc { get; init; } = "";
    /// Rapor penceresinde sonuç rozetinin rengi için (yeşil / kırmızı / nötr).
    public bool SonucIyi { get; init; }
    public bool SonucKotu { get; init; }
    public string CevapEtiketi { get; init; } = "";
    public string Cevap { get; init; } = "";
    public bool DogruCevapVar { get; init; }
    public string DogruCevap { get; init; } = "";
    public bool KodMu { get; init; }
    public string ZamanSatiri { get; init; } = "";
    public string BellekSatiri { get; init; } = "";
    public bool DerlemeCiktisiVar { get; init; }
    public string DerlemeCiktisi { get; init; } = "";

    public static CevapRaporSatiri Olustur(StudentAnswerReportDto a)
    {
        bool kod = a.Type == QuestionType.Code;
        bool bos = string.IsNullOrWhiteSpace(a.Answer);

        string sonuc;
        if (!kod) sonuc = a.IsCorrect ? "✓ Doğru" : (bos ? "Boş bırakıldı" : "✗ Yanlış");
        else if (a.CompileSuccess is null) sonuc = bos ? "Boş bırakıldı" : "Değerlendiriliyor... (birkaç saniye sonra raporu yenileyin)";
        else if (a.CompileSuccess == false) sonuc = "✗ Derleme hatası";
        else sonuc = $"✓ Derlendi  •  {a.PassedTests ?? 0} / {a.TotalTests ?? 0} test geçti";

        return new CevapRaporSatiri
        {
            Baslik = $"{a.OrderNo}. soru  •  {RaporBicim.TurAdi(a.Type)}  •  {a.EarnedPoints:0.##} / {a.MaxPoints:0.##} puan",
            Metin = a.Text,
            Sonuc = sonuc,
            SonucIyi = sonuc.StartsWith("✓"),
            SonucKotu = sonuc.StartsWith("✗"),
            CevapEtiketi = kod ? "Öğrencinin kodu" : "Öğrencinin cevabı",
            Cevap = bos ? "(boş)"
                  : a.Type == QuestionType.MultipleChoice && int.TryParse(a.Answer, out int sik)
                      ? $"{(char)('A' + sik)} şıkkı"
                      : a.Answer,
            DogruCevapVar = !kod && a.CorrectAnswerText != "",
            DogruCevap = "Doğru cevap: " + a.CorrectAnswerText,
            KodMu = kod,
            ZamanSatiri = $"Zaman karmaşıklığı: ölçülen {RaporBicim.Karmasiklik(a.MeasuredTimeComplexity)}, " +
                          $"beklenen {RaporBicim.Karmasiklik(a.ExpectedTimeComplexity)}  →  {RaporBicim.Uygunluk(a.TimeComplexityOk)}",
            BellekSatiri = $"Bellek karmaşıklığı: ölçülen {RaporBicim.Karmasiklik(a.MeasuredSpaceComplexity)}, " +
                           $"beklenen {RaporBicim.Karmasiklik(a.ExpectedSpaceComplexity)}  →  {RaporBicim.Uygunluk(a.SpaceComplexityOk)}",
            DerlemeCiktisiVar = !string.IsNullOrWhiteSpace(a.CompileOutput),
            DerlemeCiktisi = a.CompileOutput ?? ""
        };
    }
}