using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OdevSistemi.Ortak;

/// <summary>
/// Kod tarafında renk gerektiğinde ortak temadaki (Ortak/Tema.axaml) fırçayı verir.
/// Böylece renkler tek yerden yönetilir: Renk.Al("Visne"), Renk.Al("Hata") ...
/// </summary>
public static class Renk
{
    public static IBrush Al(string anahtar) =>
        Application.Current?.FindResource(anahtar) as IBrush ?? Brushes.Black;
}
