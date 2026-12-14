using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using OdevSistemi.InstructorUI.Models;
using OdevSistemi.Shared;
using OdevSistemi.Shared.Contracts;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.InstructorUI.Services;

public class ApiEgitmenServisi : IEgitmenServisi
{
    private readonly HttpClient _http;

    public ApiEgitmenServisi(string sunucuAdresi)
    {
        _http = new HttpClient { BaseAddress = new Uri(sunucuAdresi), Timeout = TimeSpan.FromMinutes(2) };
    }

    public async Task<bool> GirisYapAsync(string kullaniciAdi, string sifre)
    {
        var istek = new LoginRequest
        {
            Username = kullaniciAdi,
            Password = sifre,
            RequiredRole = UserRole.Instructor   // öğrenci hesabı eğitmen uygulamasına giremesin
        };

        var yanit = await _http.PostAsJsonAsync("api/auth/login", istek);
        if (yanit.StatusCode == HttpStatusCode.Unauthorized) return false;
        await HataVarsaFirlat(yanit);

        var giris = await yanit.Content.ReadFromJsonAsync<LoginResponse>()
                    ?? throw new Exception("Sunucudan boş cevap geldi.");

        // Bundan sonraki tüm isteklerde token gönderilir
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", giris.Token);
        return true;
    }


    public Task<List<string>> KategorileriGetirAsync() =>
        GetAsync<List<string>>("api/questions/categories");

    public async Task<List<Soru>> SorulariGetirAsync(string? kategori = null)
    {
        var adres = kategori is null ? "api/questions" : $"api/questions?category={Uri.EscapeDataString(kategori)}";
        var liste = await GetAsync<List<QuestionDto>>(adres);
        return liste.Select(SoruyaCevir).ToList();
    }

    public async Task SoruEkleAsync(Soru soru) =>
        await HataVarsaFirlat(await _http.PostAsJsonAsync("api/questions", IstegeCevir(soru)));

    public async Task SoruGuncelleAsync(Soru soru) =>
        await HataVarsaFirlat(await _http.PutAsJsonAsync($"api/questions/{soru.Id}", IstegeCevir(soru)));

    public async Task SoruSilAsync(int id) =>
        await HataVarsaFirlat(await _http.DeleteAsync($"api/questions/{id}"));


    public async Task<Sinav> SinavOlusturAsync(Sinav sinav)
    {
        var istek = new ExamSaveRequest
        {
            Title = sinav.Ad,
            DurationMinutes = sinav.SureDakika,
            Questions = sinav.Sorular
                .Select(s => new ExamQuestionItemRequest { QuestionId = s.SoruId, Points = s.Puan })
                .ToList()
        };

        var yanit = await _http.PostAsJsonAsync("api/exams", istek);
        await HataVarsaFirlat(yanit);
        var d = await yanit.Content.ReadFromJsonAsync<ExamDetailDto>()
                ?? throw new Exception("Sunucudan boş cevap geldi.");

        return new Sinav
        {
            Id = d.Id,
            Ad = d.Title,
            SureDakika = d.DurationMinutes,
            SoruSayisi = d.Questions.Count,
            Durum = d.Status,
            OlusturmaTarihi = YerelSaat(d.CreatedAt),
            Sorular = d.Questions
                .Select(q => new SinavSorusu { SoruId = q.Question.Id, Puan = (int)Math.Round(q.Points) })
                .ToList()
        };
    }

    public async Task<List<Sinav>> SinavlariGetirAsync()
    {
        var liste = await GetAsync<List<ExamSummaryDto>>("api/exams");
        return liste.Select(e => new Sinav
        {
            Id = e.Id,
            Ad = e.Title,
            SureDakika = e.DurationMinutes,
            SoruSayisi = e.QuestionCount,
            Durum = e.Status,
            OlusturmaTarihi = YerelSaat(e.CreatedAt)
        }).ToList();
    }

    public async Task<List<BagliOgrenci>> BagliOgrencileriGetirAsync()
    {
        var liste = await GetAsync<List<ConnectedStudentDto>>("api/exam/connected");
        return liste.Select(o => new BagliOgrenci
        {
            OgrenciNo = o.StudentId.ToString(),
            AdSoyad = o.StudentName,
            IpAdresi = o.Ip ?? "-",
            BaglanmaZamani = YerelSaat(o.ConnectedAtUtc)
        }).ToList();
    }

    // Final: sunucu sınavı başlatınca ürettiği sınav kodunu döndürür ("accessCode").
    public async Task<string> SinavGonderAsync(int sinavId)
    {
        var yanit = await _http.PostAsync($"api/exam/{sinavId}/start", null);
        await HataVarsaFirlat(yanit);
        var govde = await yanit.Content.ReadFromJsonAsync<JsonElement>();
        return govde.TryGetProperty("accessCode", out var kod) ? kod.GetString() ?? "" : "";
    }
    public async Task SinavBitirAsync() =>
    await HataVarsaFirlat(await _http.PostAsync("api/exam/stop", null));

    public async Task<List<SinavSonucu>> SonuclariGetirAsync(int sinavId)
    {
        var liste = await GetAsync<List<ExamResultRowDto>>($"api/exam/{sinavId}/results");
        return liste.Select(r => new SinavSonucu
        {
            OgrenciNo = r.StudentId.ToString(),
            AdSoyad = r.StudentName,
            Puan = r.TotalScore,
            MaxPuan = r.MaxScore,
            TeslimZamani = YerelSaat(r.SubmittedAtUtc),
            IpAdresi = r.ClientIp ?? "-"
        }).ToList();
    }

    public Task<List<string>> LogDosyalariGetirAsync() =>
        GetAsync<List<string>>("api/logs");

    public async Task<string> LogIcerigiGetirAsync(string dosyaAdi)
    {
        var satirlar = await GetAsync<string[]>($"api/logs/{Uri.EscapeDataString(dosyaAdi)}");
        return string.Join(Environment.NewLine, satirlar);
    }
        // ---------------- Final: kod deneme ve raporlar ----------------

    public async Task<KodDegerlendirmeYaniti> KodDegerlendirAsync(int soruId, string kod)
    {
        var yanit = await _http.PostAsJsonAsync($"api/code/evaluate/{soruId}", new { code = SatirSonu(kod) });
        await HataVarsaFirlat(yanit);
        return await yanit.Content.ReadFromJsonAsync<KodDegerlendirmeYaniti>()
               ?? throw new Exception("Sunucudan boş cevap geldi.");
    }

    public async Task<ExamReportDto> SinavRaporuGetirAsync(int sinavId, string? sinif = null)
    {
        var adres = $"api/reports/exams/{sinavId}" +
                    (sinif is null ? "" : $"?className={Uri.EscapeDataString(sinif)}");
        var rapor = await GetAsync<ExamReportDto>(adres);
        foreach (var o in rapor.Students) o.SubmittedAt = YerelSaat(o.SubmittedAt);
        return rapor;
    }

    public async Task<StudentExamReportDto> OgrenciRaporuGetirAsync(int sinavId, int ogrenciId)
    {
        var rapor = await GetAsync<StudentExamReportDto>($"api/reports/exams/{sinavId}/students/{ogrenciId}");
        rapor.Student.SubmittedAt = YerelSaat(rapor.Student.SubmittedAt);
        return rapor;
    }
    // ---------------- Yardımcılar ----------------

    private async Task<T> GetAsync<T>(string adres)
    {
        var yanit = await _http.GetAsync(adres);
        await HataVarsaFirlat(yanit);
        return await yanit.Content.ReadFromJsonAsync<T>()
               ?? throw new Exception("Sunucudan boş cevap geldi.");
    }

    // Sunucu {"message": "..."} döndürürse o mesajı ekranda göstermek için fırlatır
    private static async Task HataVarsaFirlat(HttpResponseMessage yanit)
    {
        if (yanit.IsSuccessStatusCode) return;
        if (yanit.StatusCode == HttpStatusCode.Unauthorized)
            throw new Exception("Oturum süresi doldu, lütfen tekrar giriş yapın.");

        string mesaj = $"Sunucu hatası ({(int)yanit.StatusCode})";
        try
        {
            var govde = await yanit.Content.ReadFromJsonAsync<JsonElement>();
            if (govde.ValueKind == JsonValueKind.Object && govde.TryGetProperty("message", out var m))
                mesaj = m.GetString() ?? mesaj;
        }
        catch { /* gövde JSON değilse varsayılan mesaj kalır */ }

        throw new Exception(mesaj);
    }

    // Sunucu saatleri UTC tutuyor, ekranda Türkiye saati görünsün
    private static DateTime YerelSaat(DateTime t) =>
        t.Kind == DateTimeKind.Local ? t : DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime();

        private static Soru SoruyaCevir(QuestionDto q)
    {
        var soru = new Soru
        {
            Id = q.Id,
            Metin = q.Text,
            Kategori = q.Category,
            Puan = (int)Math.Round(q.DefaultPoints),
            Tur = q.Type switch
            {
                QuestionType.MultipleChoice => SoruTuru.CoktanSecmeli,
                QuestionType.Classic => SoruTuru.Klasik,
                _ => SoruTuru.Kod
            }
        };

        switch (soru.Tur)
        {
            case SoruTuru.CoktanSecmeli:
                soru.Secenekler = q.Options;
                soru.DogruSecenekIndex = int.TryParse(q.CorrectAnswer, out var i) ? i : -1;
                break;

            case SoruTuru.Klasik:
                soru.KlasikCevapAnahtari = q.CorrectAnswer;
                break;

            case SoruTuru.Kod:
                soru.BaslangicKodu = q.StarterCode;
                soru.BeklenenZaman = q.ExpectedTimeComplexity;
                soru.BeklenenBellek = q.ExpectedSpaceComplexity;
                soru.KarmasiklikGirdisi = q.ComplexityInput;
                soru.TestAgirligi = q.TestWeight;
                soru.KarmasiklikAgirligi = q.ComplexityWeight;
                soru.Testler = q.TestCases
                    .OrderBy(t => t.OrderNo)
                    .Select(t => new TestSenaryosu { Girdi = t.Input, BeklenenCikti = t.ExpectedOutput, Ornek = t.IsSample })
                    .ToList();
                break;
        }
        return soru;
    }

    private static QuestionSaveRequest IstegeCevir(Soru s)
    {
        var istek = new QuestionSaveRequest
        {
            Type = s.Tur switch
            {
                SoruTuru.CoktanSecmeli => QuestionType.MultipleChoice,
                SoruTuru.Klasik => QuestionType.Classic,
                _ => QuestionType.Code
            },
            Category = s.Kategori,
            Text = s.Metin,
            DefaultPoints = s.Puan
        };

        switch (s.Tur)
        {
            case SoruTuru.CoktanSecmeli:
                istek.Options = s.Secenekler;
                istek.CorrectAnswer = s.DogruSecenekIndex.ToString();
                break;

            case SoruTuru.Klasik:
                istek.CorrectAnswer = s.KlasikCevapAnahtari ?? "";
                break;

            case SoruTuru.Kod:
                istek.StarterCode = SatirSonu(s.BaslangicKodu);
                istek.ExpectedTimeComplexity = s.BeklenenZaman;
                istek.ExpectedSpaceComplexity = s.BeklenenBellek;
                istek.ComplexityInput = s.KarmasiklikGirdisi;
                istek.TestWeight = s.TestAgirligi;
                istek.ComplexityWeight = s.KarmasiklikAgirligi;
                istek.TestCases = s.Testler
                    .Select(t => new TestCaseSaveRequest
                    {
                        Input = SatirSonu(t.Girdi),
                        ExpectedOutput = SatirSonu(t.BeklenenCikti),
                        IsSample = t.Ornek
                    })
                    .ToList();
                break;
        }
        return istek;
    }

    // Windows'ta metin kutuları satır sonunu "\r\n" yazar; sunucuya hep "\n" gitsin
    private static string SatirSonu(string metin) => metin.Replace("\r\n", "\n");
}