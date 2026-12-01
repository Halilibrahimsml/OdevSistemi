using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using System.IO;
using System.Linq;
using Avalonia.Platform.Storage;
using Avalonia.Interactivity;
using OdevSistemi.InstructorUI.Models;
using OdevSistemi.InstructorUI.Services;

namespace OdevSistemi.InstructorUI.Views;

public partial class SoruBankasiView : UserControl
{
    private const string Tumu = "Tümü";
    private bool _yukleniyor;

    private Window? AnaPencere => TopLevel.GetTopLevel(this) as Window;

    public SoruBankasiView()
    {
        InitializeComponent();
        _ = Calistir(YukleAsync);
    }

    // Kategorileri ve tabloyu baştan yükler, seçili filtreyi korur
    private async Task YukleAsync()
    {
        _yukleniyor = true;
        var onceki = KategoriFiltresi.SelectedItem as string ?? Tumu;
        var liste = new List<string> { Tumu };
        liste.AddRange(await Servis.Aktif.KategorileriGetirAsync());
        KategoriFiltresi.ItemsSource = liste;
        KategoriFiltresi.SelectedItem = liste.Contains(onceki) ? onceki : Tumu;
        _yukleniyor = false;

        await TabloyuYenileAsync();
    }

    private async Task TabloyuYenileAsync()
    {
        var secili = KategoriFiltresi.SelectedItem as string;
        var sorular = await Servis.Aktif.SorulariGetirAsync(secili is null || secili == Tumu ? null : secili);
        SoruTablosu.ItemsSource = sorular;
        DurumMetni.Text = $"{sorular.Count} soru listeleniyor";
    }

    private async void KategoriFiltresi_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_yukleniyor) await Calistir(TabloyuYenileAsync);
    }

    private async void YeniSoru_Click(object? sender, RoutedEventArgs e) => await Calistir(async () =>
    {
        if (AnaPencere is null) return;
        var form = new SoruFormWindow(null, await Servis.Aktif.KategorileriGetirAsync());
        var yeni = await form.ShowDialog<Soru?>(AnaPencere);
        if (yeni is null) return;

        await Servis.Aktif.SoruEkleAsync(yeni);
        await YukleAsync();
        DurumMetni.Text = "Soru eklendi.";
    });

    private async void YeniKodSorusu_Click(object? sender, RoutedEventArgs e) => await Calistir(async () =>
    {
        if (AnaPencere is null) return;
        var form = new KodSoruFormWindow(null, await Servis.Aktif.KategorileriGetirAsync());
        var yeni = await form.ShowDialog<Soru?>(AnaPencere);
        if (yeni is null) return;

        await Servis.Aktif.SoruEkleAsync(yeni);
        await YukleAsync();
        DurumMetni.Text = "Kod sorusu eklendi.";
    });

    private async void Duzenle_Click(object? sender, RoutedEventArgs e) => await Calistir(SeciliyiDuzenleAsync);

    private async void SoruTablosu_DoubleTapped(object? sender, TappedEventArgs e) => await Calistir(SeciliyiDuzenleAsync);
    
    private async Task SeciliyiDuzenleAsync()
    {
        if (SoruTablosu.SelectedItem is not Soru secili)
        {
            DurumMetni.Text = "Önce tablodan bir soru seçin.";
            return;
        }
        if (AnaPencere is null) return;

        var kategoriler = await Servis.Aktif.KategorileriGetirAsync();
        Window form = secili.Tur == SoruTuru.Kod
            ? new KodSoruFormWindow(secili, kategoriler)
            : new SoruFormWindow(secili, kategoriler);

        var guncel = await form.ShowDialog<Soru?>(AnaPencere);
        if (guncel is null) return;

        await Servis.Aktif.SoruGuncelleAsync(guncel);
        await YukleAsync();
        DurumMetni.Text = "Soru güncellendi.";
    }

    private async void Sil_Click(object? sender, RoutedEventArgs e) => await Calistir(async () =>
    {
        if (SoruTablosu.SelectedItem is not Soru secili)
        {
            DurumMetni.Text = "Önce tablodan bir soru seçin.";
            return;
        }

        var kisa = secili.Metin.Length > 60 ? secili.Metin[..60] + "..." : secili.Metin;
        if (!await Diyalog.OnaylaAsync(AnaPencere, $"\"{kisa}\" sorusu silinsin mi?", "Soruyu Sil"))
            return;

        await Servis.Aktif.SoruSilAsync(secili.Id);
        await YukleAsync();
        DurumMetni.Text = "Soru silindi.";
    });
    private async void CozumuDene_Click(object? sender, RoutedEventArgs e) => await Calistir(async () =>
    {
        if (SoruTablosu.SelectedItem is not Soru secili || secili.Tur != SoruTuru.Kod)
        {
            DurumMetni.Text = "Önce tablodan bir kod sorusu seçin.";
            return;
        }
        if (AnaPencere is null) return;
        await new KodDenemeWindow(secili).ShowDialog(AnaPencere);
    });
    private async void PdfAktar_Click(object? sender, RoutedEventArgs e) => await Calistir(async () =>
{
    if (AnaPencere is null) return;

    var dosyalar = await AnaPencere.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
    {
        Title = "Soru PDF'ini seçin",
        AllowMultiple = false,
        FileTypeFilter = new[] { new FilePickerFileType("PDF dosyası") { Patterns = new[] { "*.pdf" } } }
    });
    if (dosyalar.Count == 0) return;

    DurumMetni.Text = "PDF okunuyor...";
    byte[] icerik;
    await using (var akis = await dosyalar[0].OpenReadAsync())
    using (var bellek = new MemoryStream())
    {
        await akis.CopyToAsync(bellek);
        icerik = bellek.ToArray();
    }

    // Okuma arka planda yapılsın, pencere donmasın
    var sonuc = await Task.Run(() => PdfSoruOkuyucu.Oku(icerik));
    if (sonuc.Sorular.Count == 0)
    {
        DurumMetni.Text = string.Join(" ", sonuc.Uyarilar);
        return;
    }

    var dosyaAdi = System.IO.Path.GetFileNameWithoutExtension(dosyalar[0].Name);
    var pencere = new PdfIceAktarWindow(dosyaAdi, sonuc, await Servis.Aktif.KategorileriGetirAsync());
    var eklenecekler = await pencere.ShowDialog<List<Soru>?>(AnaPencere);
    if (eklenecekler is null || eklenecekler.Count == 0)
    {
        DurumMetni.Text = "PDF aktarımı iptal edildi.";
        return;
    }

    int basarili = 0;
    var hatalar = new List<string>();
    foreach (var soru in eklenecekler)
    {
        try
        {
            await Servis.Aktif.SoruEkleAsync(soru);
            basarili++;
        }
        catch (Exception ex)
        {
            hatalar.Add($"\"{Kisalt(soru.Metin)}\": {ex.Message}");
        }
    }

    await YukleAsync();
    DurumMetni.Text = $"PDF'ten {basarili} soru eklendi." +
                      (hatalar.Count > 0 ? $" {hatalar.Count} soru eklenemedi: {string.Join("; ", hatalar)}" : "");
});

private static string Kisalt(string metin) => metin.Length > 40 ? metin[..40] + "..." : metin;

    // Sunucu hatası olursa uygulama çökmesin, durum satırında gösterilsin
    private async Task Calistir(Func<Task> islem)
    {
        try { await islem(); }
        catch (Exception ex) { DurumMetni.Text = "Hata: " + ex.Message; }
    }
}