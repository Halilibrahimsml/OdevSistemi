namespace OdevSistemi.Shared;

/// <summary>Karmaşıklık değerlerini ekranda gösterilecek metne çevirir. Kullanım: deger.ToText()</summary>
public static class ComplexityText
{
    public static string ToText(this ComplexityClass c) => c switch
    {
        ComplexityClass.O1 => "O(1)",
        ComplexityClass.OLogN => "O(log n)",
        ComplexityClass.ON => "O(n)",
        ComplexityClass.ONLogN => "O(n log n)",
        ComplexityClass.ON2 => "O(n²)",
        ComplexityClass.ON3 => "O(n³)",
        ComplexityClass.O2N => "O(2ⁿ)",
        _ => "Bilinmiyor"
    };
}