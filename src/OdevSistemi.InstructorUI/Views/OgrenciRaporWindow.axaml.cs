using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using OdevSistemi.InstructorUI.Models;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.InstructorUI.Views;

public partial class OgrenciRaporWindow : Window
{
    public OgrenciRaporWindow() : this(new StudentExamReportDto()) { }

    public OgrenciRaporWindow(StudentExamReportDto rapor)
    {
        InitializeComponent();
        var o = rapor.Student;

        Title = $"Öğrenci Raporu: {o.FullName}";
        AdMetni.Text = $"{o.FullName}  ({o.Username})";
        BilgiMetni.Text = $"Sınıf: {o.ClassName}  •  Puan: {o.Score:0.##} / {o.MaxScore:0.##} (%{o.SuccessPercent:0.#})  •  " +
                          $"Doğru: {o.CorrectCount} / {o.QuestionCount}  •  Teslim: {o.SubmittedAt:dd.MM.yyyy HH:mm:ss}  •  IP: {o.ClientIp}";

        CevapListesi.ItemsSource = rapor.Answers
            .OrderBy(a => a.OrderNo)
            .Select(CevapRaporSatiri.Olustur)
            .ToList();
    }

    private void Kapat_Click(object? sender, RoutedEventArgs e) => Close();
}