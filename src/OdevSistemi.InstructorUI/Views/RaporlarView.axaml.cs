using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using OdevSistemi.InstructorUI.Models;
using OdevSistemi.InstructorUI.Services;

namespace OdevSistemi.InstructorUI.Views;

public partial class RaporlarView : UserControl
{
    private const string TumSiniflar = "Tüm sınıflar";
    private bool _yukleniyor;

    private Window? AnaPencere => TopLevel.GetTopLevel(this) as Window;

    public RaporlarView()
    {
        InitializeComponent();
        _ = Calistir(SinavlariYukleAsync);
    }

    private async Task SinavlariYukleAsync()
    {
        var sinavlar = (await Servis.Aktif.SinavlariGetirAsync())
                       .OrderByDescending(s => s.OlusturmaTarihi).ToList();

        _yukleniyor = true;
        SinavSecimi.ItemsSource = sinavlar;
        SinavSecimi.SelectedItem = sinavlar.FirstOrDefault();
        SinifSecimi.ItemsSource = new List<string> { TumSiniflar };
        SinifSecimi.SelectedIndex = 0;
        _yukleniyor = false;

        if (sinavlar.Count == 0)
        {
            DurumMetni.Text = "Henüz sınav yok.";
            return;
        }
        await RaporuYukleAsync(sinifListesiniYenile: true);
    }

    // Sınav değişince sınıf listesi baştan doldurulur; sınıf seçilince sadece o sınıfın raporu istenir
    private async Task RaporuYukleAsync(bool sinifListesiniYenile)
    {
        if (SinavSecimi.SelectedItem is not Sinav sinav) return;

        string? sinif = SinifSecimi.SelectedItem as string;
        if (sinifListesiniYenile || sinif == TumSiniflar) sinif = null;

        DurumMetni.Text = "Rapor yükleniyor...";
        var rapor = await Servis.Aktif.SinavRaporuGetirAsync(sinav.Id, sinif);

        if (sinifListesiniYenile)
        {
            _yukleniyor = true;
            var siniflar = new List<string> { TumSiniflar };
            siniflar.AddRange(rapor.Classes.Select(c => c.ClassName));
            SinifSecimi.ItemsSource = siniflar;
            SinifSecimi.SelectedIndex = 0;
            _yukleniyor = false;
        }

        var genel = rapor.Overall;
        TeslimEden.Text = genel.SubmissionCount.ToString();
        Ortalama.Text = RaporBicim.Sayi(genel.AverageScore);
        EnYuksek.Text = RaporBicim.Sayi(genel.HighestScore);
        EnDusuk.Text = RaporBicim.Sayi(genel.LowestScore);
        Basari.Text = RaporBicim.Yuzde(genel.AverageSuccessPercent);

        var kod = rapor.Code;
        KodOzeti.Text = kod is null
            ? "Bu sınavda kod sorusu yok."
            : $"Kod soruları  •  derlenen kod: {RaporBicim.Yuzde(kod.CompileSuccessRate)}  •  " +
              $"geçen test: {RaporBicim.Yuzde(kod.TestPassRate)}  •  " +
              $"zaman karmaşıklığı uygun: {RaporBicim.Yuzde(kod.TimeComplexityOkRate)}  •  " +
              $"bellek karmaşıklığı uygun: {RaporBicim.Yuzde(kod.SpaceComplexityOkRate)}";

        OgrenciTablosu.ItemsSource = rapor.Students.Select(OgrenciRaporSatiri.Olustur).ToList();
        SinifTablosu.ItemsSource = rapor.Classes.Select(SinifRaporSatiri.Olustur).ToList();
        SoruIstatistikTablosu.ItemsSource = rapor.Questions.Select(SoruRaporSatiri.Olustur).ToList();

        DurumMetni.Text = $"{rapor.Title}  •  {rapor.QuestionCount} soru  •  toplam {rapor.MaxScore:0.##} puan  •  " +
                          $"Son güncelleme {DateTime.Now:HH:mm:ss}. Öğrencinin detayını görmek için satırına çift tıklayın.";
    }

    private async void SinavSecimi_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_yukleniyor) await Calistir(() => RaporuYukleAsync(sinifListesiniYenile: true));
    }

    private async void SinifSecimi_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_yukleniyor) await Calistir(() => RaporuYukleAsync(sinifListesiniYenile: false));
    }

    private async void Yenile_Click(object? sender, RoutedEventArgs e) =>
        await Calistir(() => RaporuYukleAsync(sinifListesiniYenile: false));

    private async void OgrenciTablosu_DoubleTapped(object? sender, TappedEventArgs e) => await Calistir(async () =>
    {
        if (OgrenciTablosu.SelectedItem is not OgrenciRaporSatiri satir) return;
        if (SinavSecimi.SelectedItem is not Sinav sinav || AnaPencere is null) return;

        var detay = await Servis.Aktif.OgrenciRaporuGetirAsync(sinav.Id, satir.OgrenciId);
        await new OgrenciRaporWindow(detay).ShowDialog(AnaPencere);
    });

    private async Task Calistir(Func<Task> islem)
    {
        try { await islem(); }
        catch (Exception ex) { DurumMetni.Text = "Hata: " + ex.Message; }
    }
}