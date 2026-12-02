using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using OdevSistemi.Shared;

namespace OdevSistemi.InstructorUI.Models;

public enum SoruTuru { CoktanSecmeli, Klasik, Kod }

public class Soru
{
    public int Id { get; set; }
    public string Metin { get; set; } = "";
    public SoruTuru Tur { get; set; }
    public string Kategori { get; set; } = "";
    public List<string> Secenekler { get; set; } = new();
    public int DogruSecenekIndex { get; set; } = -1;
    public string? KlasikCevapAnahtari { get; set; }
    public int Puan { get; set; } = 10;

    // Final: kod sorusu alanları (sadece Tur = Kod iken kullanılır)
    public string BaslangicKodu { get; set; } = "";
    public ComplexityClass BeklenenZaman { get; set; } = ComplexityClass.ON;
    public ComplexityClass BeklenenBellek { get; set; } = ComplexityClass.O1;
    public ComplexityInputKind KarmasiklikGirdisi { get; set; } = ComplexityInputKind.Number;
    public int TestAgirligi { get; set; } = 70;
    public int KarmasiklikAgirligi { get; set; } = 30;
    public List<TestSenaryosu> Testler { get; set; } = new();

    public string TurAdi => Tur switch
    {
        SoruTuru.CoktanSecmeli => "Çoktan Seçmeli",
        SoruTuru.Klasik => "Klasik",
        _ => "Kod (C)"
    };
}

// Kod sorusunun bir test senaryosu. Formda düzenlenirken liste anında güncellensin diye ObservableObject.
public partial class TestSenaryosu : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ozet))]
    private string _girdi = "";

    [ObservableProperty]
    private string _beklenenCikti = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ozet))]
    private bool _ornek;

    public string Ozet
    {
        get
        {
            var ilkSatir = Girdi.Split('\n')[0].Trim();
            if (ilkSatir.Length > 25) ilkSatir = ilkSatir[..25] + "...";
            return $"{(Ornek ? "Örnek" : "Gizli")}  •  girdi: {(ilkSatir == "" ? "(boş)" : ilkSatir)}";
        }
    }
}

public class SinavSorusu
{
    public int SoruId { get; set; }
    public int Puan { get; set; } = 10;
}

public class Sinav
{
    public int Id { get; set; }
    public string Ad { get; set; } = "";
    public int SureDakika { get; set; }
    public List<SinavSorusu> Sorular { get; set; } = new();
    public DateTime OlusturmaTarihi { get; set; } = DateTime.Now;
    public int SoruSayisi { get; set; }
    public string Durum { get; set; } = "";

    public override string ToString() =>
        $"{Ad}  ({OlusturmaTarihi:dd.MM.yyyy HH:mm})" + (Durum == "" ? "" : $"  •  {Durum}");
}

public class BagliOgrenci
{
    public string OgrenciNo { get; set; } = "";
    public string AdSoyad { get; set; } = "";
    public string IpAdresi { get; set; } = "";
    public DateTime BaglanmaZamani { get; set; }
}

public class SinavSonucu
{
    public string OgrenciNo { get; set; } = "";
    public string AdSoyad { get; set; } = "";
    public double Puan { get; set; }
    public double MaxPuan { get; set; }
    public DateTime TeslimZamani { get; set; }
    public string IpAdresi { get; set; } = "";

    public string PuanMetni => $"{Puan:0.#} / {MaxPuan:0.#}";
    public double Yuzde => MaxPuan == 0 ? 0 : Math.Round(100 * Puan / MaxPuan, 1);
}