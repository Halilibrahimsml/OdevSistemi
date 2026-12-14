using System.Collections.Generic;
using System.Threading.Tasks;
using OdevSistemi.InstructorUI.Models;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.InstructorUI.Services;

public interface IEgitmenServisi
{
    Task<bool> GirisYapAsync(string kullaniciAdi, string sifre);
    Task<List<string>> KategorileriGetirAsync();
    Task<List<Soru>> SorulariGetirAsync(string? kategori = null);
    Task SoruEkleAsync(Soru soru);
    Task SoruGuncelleAsync(Soru soru);
    Task SoruSilAsync(int id);
    Task<Sinav> SinavOlusturAsync(Sinav sinav);
    Task<List<Sinav>> SinavlariGetirAsync();
    Task<List<BagliOgrenci>> BagliOgrencileriGetirAsync();
    Task<string> SinavGonderAsync(int sinavId);   // Final: donus = sinav kodu (ogrenciler bu kodla girer)
    Task SinavBitirAsync();
    Task<List<SinavSonucu>> SonuclariGetirAsync(int sinavId);
    Task<List<string>> LogDosyalariGetirAsync();
    Task<string> LogIcerigiGetirAsync(string dosyaAdi);
        // Final: kod deneme ve raporlar
    Task<KodDegerlendirmeYaniti> KodDegerlendirAsync(int soruId, string kod);
    Task<ExamReportDto> SinavRaporuGetirAsync(int sinavId, string? sinif = null);
    Task<StudentExamReportDto> OgrenciRaporuGetirAsync(int sinavId, int ogrenciId);
}

public static class Servis
{
    public static IEgitmenServisi Aktif { get; set; } =
        new ApiEgitmenServisi($"http://localhost:{OdevSistemi.Shared.ServerInfo.Port}");
}