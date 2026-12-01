namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>
/// Programın çıktısını beklenen çıktıyla karşılaştırır.
/// Görünmeyen farklar yüzünden doğru çözüm yanlış sayılmasın diye karşılaştırmadan önce:
///  - Windows (\r\n) ve Linux (\n) satır sonları aynı kabul edilir,
///  - her satırın SONUNDAKİ boşluklar yok sayılır ("15 " = "15"),
///  - en sondaki boş satırlar yok sayılır (printf("15\n") = "15").
/// Bunların dışında çıktı birebir aynı olmalıdır (büyük/küçük harf ve satır başındaki boşluklar dahil).
/// </summary>
public static class OutputComparer
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return "";

        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var trimmed = lines.Select(l => l.TrimEnd()).ToList();

        while (trimmed.Count > 0 && trimmed[^1].Length == 0)
            trimmed.RemoveAt(trimmed.Count - 1);

        return string.Join("\n", trimmed);
    }

    public static bool AreEqual(string? actual, string? expected)
        => Normalize(actual) == Normalize(expected);
}
