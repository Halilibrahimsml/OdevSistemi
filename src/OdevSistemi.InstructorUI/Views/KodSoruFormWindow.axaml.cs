using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using OdevSistemi.InstructorUI.Models;
using OdevSistemi.Shared;

namespace OdevSistemi.InstructorUI.Views;

public partial class KodSoruFormWindow : Window
{
    // ComboBox'ta "ON" yerine "O(n)" görünsün diye küçük bir sarmalayıcı
    private sealed record KarmasiklikSecenegi(ComplexityClass Deger)
    {
        public override string ToString() => Deger.ToText();
    }

    private static readonly List<KarmasiklikSecenegi> KarmasiklikSecenekleri =
        Enum.GetValues<ComplexityClass>()
            .Where(c => c != ComplexityClass.Unknown)
            .Select(c => new KarmasiklikSecenegi(c))
            .ToList();

    private const string VarsayilanKod =
        "#include <stdio.h>\n\nint main() {\n    int n;\n    scanf(\"%d\", &n);\n    // kodunuzu buraya yazın\n    return 0;\n}\n";

    private readonly Soru? _duzenlenen;
    private readonly ObservableCollection<TestSenaryosu> _testler = new();

    public KodSoruFormWindow() : this(null, new List<string>()) { }

    public KodSoruFormWindow(Soru? soru, List<string> kategoriler)
    {
        InitializeComponent();
        _duzenlenen = soru;

        KategoriKutusu.ItemsSource = kategoriler;
        ZamanSecimi.ItemsSource = KarmasiklikSecenekleri;
        BellekSecimi.ItemsSource = KarmasiklikSecenekleri;
        TestListesi.ItemsSource = _testler;

        var kaynak = soru ?? new Soru { Tur = SoruTuru.Kod, Puan = 40, BaslangicKodu = VarsayilanKod };
        if (soru is not null)
        {
            Title = "Kod Sorusunu Düzenle";
            BaslikMetni.Text = $"Kod Sorusunu Düzenle (#{soru.Id})";
        }

        MetinKutusu.Text = kaynak.Metin;
        KategoriKutusu.Text = kaynak.Kategori;
        PuanKutusu.Value = kaynak.Puan;
        BaslangicKoduKutusu.Text = kaynak.BaslangicKodu;
        ZamanSecimi.SelectedItem = KarmasiklikSecenekleri.FirstOrDefault(s => s.Deger == kaynak.BeklenenZaman);
        BellekSecimi.SelectedItem = KarmasiklikSecenekleri.FirstOrDefault(s => s.Deger == kaynak.BeklenenBellek);
        GirdiSecimi.SelectedIndex = kaynak.KarmasiklikGirdisi == ComplexityInputKind.Array ? 1 : 0;
        TestAgirligiKutusu.Value = kaynak.TestAgirligi;
        AgirlikMetniniGuncelle();

        // Testlerin kopyasıyla çalışıyoruz: Vazgeç denirse orijinal soru bozulmasın
        foreach (var t in kaynak.Testler)
            _testler.Add(new TestSenaryosu { Girdi = t.Girdi, BeklenenCikti = t.BeklenenCikti, Ornek = t.Ornek });
        if (_testler.Count == 0)
            _testler.Add(new TestSenaryosu { Ornek = true });
        TestListesi.SelectedIndex = 0;
    }

    // Listeden seçilen test sağdaki kutulara bağlanır; kutularda yazılanlar doğrudan teste yazılır
    private void TestListesi_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (TestDetayi is null) return;
        TestDetayi.DataContext = TestListesi.SelectedItem;
        TestDetayi.IsEnabled = TestListesi.SelectedItem is not null;
    }

    private void TestEkle_Click(object? sender, RoutedEventArgs e)
    {
        var yeni = new TestSenaryosu();
        _testler.Add(yeni);
        TestListesi.SelectedItem = yeni;
    }

    private void TestSil_Click(object? sender, RoutedEventArgs e)
    {
        if (TestListesi.SelectedItem is not TestSenaryosu secili) return;
        _testler.Remove(secili);
        TestListesi.SelectedIndex = _testler.Count - 1;
    }

    private void TestAgirligi_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e) =>
        AgirlikMetniniGuncelle();

    private void AgirlikMetniniGuncelle()
    {
        if (KarmasiklikAgirligiMetni is null || TestAgirligiKutusu is null) return;
        int test = (int)(TestAgirligiKutusu.Value ?? 70);
        KarmasiklikAgirligiMetni.Text = $"Karmaşıklık ağırlığı: %{100 - test}";
    }

    private void Kaydet_Click(object? sender, RoutedEventArgs e)
    {
        var metin = MetinKutusu.Text?.Trim() ?? "";
        var kategori = KategoriKutusu.Text?.Trim() ?? "";

        if (metin == "") { HataGoster("Soru metni boş olamaz."); return; }
        if (kategori == "") { HataGoster("Kategori boş olamaz."); return; }
        if (_testler.Count == 0) { HataGoster("En az bir test senaryosu ekleyin."); return; }

        for (int i = 0; i < _testler.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(_testler[i].BeklenenCikti))
            {
                TestListesi.SelectedIndex = i;
                HataGoster($"{i + 1}. testin beklenen çıktısı boş olamaz.");
                return;
            }
        }

        if (ZamanSecimi.SelectedItem is not KarmasiklikSecenegi zaman) { HataGoster("Beklenen zaman karmaşıklığını seçin."); return; }
        if (BellekSecimi.SelectedItem is not KarmasiklikSecenegi bellek) { HataGoster("Beklenen bellek karmaşıklığını seçin."); return; }

        int testAgirligi = (int)(TestAgirligiKutusu.Value ?? 70);

        Close(new Soru
        {
            Id = _duzenlenen?.Id ?? 0,
            Tur = SoruTuru.Kod,
            Metin = metin,
            Kategori = kategori,
            Puan = (int)(PuanKutusu.Value ?? 40),
            BaslangicKodu = BaslangicKoduKutusu.Text ?? "",
            BeklenenZaman = zaman.Deger,
            BeklenenBellek = bellek.Deger,
            KarmasiklikGirdisi = GirdiSecimi.SelectedIndex == 1 ? ComplexityInputKind.Array : ComplexityInputKind.Number,
            TestAgirligi = testAgirligi,
            KarmasiklikAgirligi = 100 - testAgirligi,
            Testler = _testler.ToList()
        });
    }

    private void Vazgec_Click(object? sender, RoutedEventArgs e) => Close(null);

    private void HataGoster(string mesaj)
    {
        HataMesaji.Text = mesaj;
        HataMesaji.IsVisible = true;
    }
}