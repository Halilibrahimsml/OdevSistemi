using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OdevSistemi.Ortak;

namespace OdevSistemi.InstructorUI.Views;

public static class Diyalog
{
    public static async Task<bool> OnaylaAsync(Window? sahip, string mesaj, string baslik = "Onay")
    {
        if (sahip is null) return false;

        var pencere = new Window
        {
            Title = baslik, Width = 440, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false
        };
        var evet = new Button { Content = "Evet", MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center, Classes = { "accent" } };
        var hayir = new Button { Content = "Vazgeç", MinWidth = 90, HorizontalContentAlignment = HorizontalAlignment.Center };
        evet.Click += (_, _) => pencere.Close(true);
        hayir.Click += (_, _) => pencere.Close(false);

        pencere.Content = new DockPanel
        {
            Children =
            {
                AltCubuk(hayir, evet),
                new StackPanel
                {
                    Margin = new Thickness(28, 26, 28, 24), Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = baslik, Classes = { "h2" } },
                        new TextBlock { Text = mesaj, Classes = { "aciklama" } }
                    }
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
            Title = "Sınav Kodu", Width = 600, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var kapat = new Button { Content = "Kapat", MinWidth = 100, HorizontalContentAlignment = HorizontalAlignment.Center };
        kapat.Click += (_, _) => pencere.Close();

        pencere.Content = new DockPanel
        {
            Children =
            {
                AltCubuk(kapat),
                new StackPanel
                {
                    Margin = new Thickness(36, 34, 36, 34), Spacing = 10,
                    Children =
                    {
                        new TextBlock { Text = sinavAdi, Classes = { "h2" }, HorizontalAlignment = HorizontalAlignment.Center,
                                        TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                        new TextBlock { Text = "Sınava girmek için bu kodu yazın", Classes = { "aciklama" }, FontSize = 16,
                                        HorizontalAlignment = HorizontalAlignment.Center },
                        new Border
                        {
                            Background = Renk.Al("VisneAcik"), BorderBrush = Renk.Al("VisneCizgi"),
                            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16),
                            Padding = new Thickness(36, 14), Margin = new Thickness(0, 14, 0, 0),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            Child = new TextBlock
                            {
                                Text = kod, FontSize = 84, FontWeight = FontWeight.Bold, LetterSpacing = 14,
                                Foreground = Renk.Al("Visne"), HorizontalAlignment = HorizontalAlignment.Center
                            }
                        }
                    }
                }
            }
        };
        pencere.Show(sahip);
    }

    /// Pencerenin altındaki beyaz eylem çubuğu (düğmeler sağda).
    private static Border AltCubuk(params Button[] dugmeler)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var d in dugmeler) panel.Children.Add(d);
        var cubuk = new Border { Classes = { "altCubuk" }, Child = panel };
        DockPanel.SetDock(cubuk, Dock.Bottom);
        return cubuk;
    }
}
