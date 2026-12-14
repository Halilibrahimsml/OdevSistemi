using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace OdevSistemi.InstructorUI.Views;

public static class Diyalog
{
    public static async Task<bool> OnaylaAsync(Window? sahip, string mesaj, string baslik = "Onay")
    {
        if (sahip is null) return false;

        var pencere = new Window
        {
            Title = baslik, Width = 400, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false
        };
        var evet = new Button { Content = "Evet", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        var hayir = new Button { Content = "Vazgeç", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        evet.Click += (_, _) => pencere.Close(true);
        hayir.Click += (_, _) => pencere.Close(false);

        pencere.Content = new StackPanel
        {
            Margin = new Thickness(20), Spacing = 16,
            Children =
            {
                new TextBlock { Text = mesaj, TextWrapping = TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8, Children = { hayir, evet }
                }
            }
        };
        return await pencere.ShowDialog<bool>(sahip);
    }

    /// <summary>
    /// Final: sınav kodunu büyük harflerle gösterir (projeksiyona yansıtmak için).
    /// ShowDialog değil Show kullanılır: pencere açık kalırken eğitmen programı kullanmaya devam edebilir.
    /// </summary>
    public static void SinavKoduGoster(Window? sahip, string kod, string sinavAdi)
    {
        if (sahip is null) return;

        var pencere = new Window
        {
            Title = "Sınav Kodu", Width = 560, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var kapat = new Button { Content = "Kapat", MinWidth = 100, HorizontalAlignment = HorizontalAlignment.Center,
                                 HorizontalContentAlignment = HorizontalAlignment.Center };
        kapat.Click += (_, _) => pencere.Close();

        pencere.Content = new StackPanel
        {
            Margin = new Thickness(30), Spacing = 14,
            Children =
            {
                new TextBlock { Text = sinavAdi, FontSize = 20, FontWeight = FontWeight.SemiBold,
                                HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = "Sınava girmek için bu kodu yazın:", FontSize = 16,
                                HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = kod, FontSize = 80, FontWeight = FontWeight.Bold, LetterSpacing = 8,
                                HorizontalAlignment = HorizontalAlignment.Center },
                kapat
            }
        };
        pencere.Show(sahip);
    }
}