using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using OdevSistemi.InstructorUI.Models;
using OdevSistemi.InstructorUI.Services;

namespace OdevSistemi.InstructorUI.Views;

public partial class KodDenemeWindow : Window
{
    private readonly Soru _soru;

    public KodDenemeWindow() : this(new Soru()) { }

    public KodDenemeWindow(Soru soru)
    {
        InitializeComponent();
        _soru = soru;
        BaslikMetni.Text = $"Çözümü Dene: Soru #{soru.Id}";
        SoruMetni.Text = soru.Metin;
        KodKutusu.Text = soru.BaslangicKodu;
    }

    private async void Degerlendir_Click(object? sender, RoutedEventArgs e)
    {
        DegerlendirButonu.IsEnabled = false;
        DurumMetni.Text = "Derleniyor, testler çalıştırılıyor ve karmaşıklık ölçülüyor. Bu işlem 10-20 saniye sürebilir...";
        Temizle();

        try
        {
            var yanit = await Servis.Aktif.KodDegerlendirAsync(_soru.Id, KodKutusu.Text ?? "");
            Goster(yanit);
        }
        catch (Exception ex)
        {
            DurumMetni.Text = "Hata: " + ex.Message;
        }
        finally
        {
            DegerlendirButonu.IsEnabled = true;
        }
    }

    private void Goster(KodDegerlendirmeYaniti yanit)
    {
        var r = yanit.Result;
        PuanMetni.Text = $"Puan: {r.Points:0.##} / {yanit.MaxPoints:0.##}   " +
                         $"(test %{yanit.TestWeight}, karmaşıklık %{yanit.ComplexityWeight})";

        DerlemeCiktisi.Text = r.CompileOutput;
        DerlemeCiktisi.IsVisible = !string.IsNullOrWhiteSpace(r.CompileOutput);

        if (!r.Compiled)
        {
            DurumMetni.Text = "✗ Derleme hatası. gcc'nin mesajı aşağıda.";
            return;
        }

        DurumMetni.Text = $"✓ Derlendi  •  {r.PassedTests} / {r.TotalTests} test geçti";
        TestTablosu.ItemsSource = r.Tests;

        var k = r.Complexity;
        if (k is null)
        {
            ZamanMetni.Text = "Hiç test geçmediği için karmaşıklık ölçülmedi.";
            return;
        }

        ZamanMetni.Text = $"Zaman: ölçülen {k.TimeText}, beklenen {yanit.ExpectedTime}  →  {(r.TimeOk ? "✓ uygun" : "✗ uygun değil")}";
        BellekMetni.Text = $"Bellek: ölçülen {k.SpaceText}, beklenen {yanit.ExpectedSpace}  →  {(r.SpaceOk ? "✓ uygun" : "✗ uygun değil")}";
        NotMetni.Text = string.Join("  ", new[] { k.TimeNote, k.SpaceNote }.Where(s => !string.IsNullOrWhiteSpace(s)));
        OlcumTablosu.ItemsSource = k.Samples;
    }

    private void Temizle()
    {
        PuanMetni.Text = "";
        DerlemeCiktisi.IsVisible = false;
        TestTablosu.ItemsSource = null;
        ZamanMetni.Text = "";
        BellekMetni.Text = "";
        NotMetni.Text = "";
        OlcumTablosu.ItemsSource = null;
    }

    private void Kapat_Click(object? sender, RoutedEventArgs e) => Close();
}