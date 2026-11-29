namespace OdevSistemi.Shared;

/// <summary>Kullanıcı rolü. Eğitmen ve öğrenci farklı yetkilere sahiptir.</summary>
public enum UserRole
{
    Instructor = 0,
    Student = 1
}

/// <summary>Soru tipi.</summary>
public enum QuestionType
{
    MultipleChoice = 0,
    Classic = 1,
    Code = 2          // Final: C programlama sorusu
}

/// <summary>
/// Zaman veya bellek karmaşıklık sınıfı (küçükten büyüğe sıralı).
/// Sıralı olması önemli: "ölçülen <= beklenen" karşılaştırması bu sayılarla yapılabiliyor.
/// </summary>
public enum ComplexityClass
{
    Unknown = 0,      // ölçülemedi / belirtilmedi
    O1 = 1,           // O(1)
    OLogN = 2,        // O(log n)
    ON = 3,           // O(n)
    ONLogN = 4,       // O(n log n)
    ON2 = 5,          // O(n²)
    ON3 = 6,          // O(n³)
    O2N = 7           // O(2ⁿ)
}

/// <summary>
/// Karmaşıklık ölçümünde programa verilecek girdinin türü.
/// Motor, n'i büyüterek (1000, 2000, 4000...) bu şekilde girdi üretir.
/// </summary>
public enum ComplexityInputKind
{
    Number = 0,       // stdin: sadece n
    Array = 1         // stdin: önce n, sonra n tane rastgele tamsayı
}