namespace OdevSistemi.Shared.Dtos;

/// <summary>Sunucunun eğitmene döndüğü soru bilgisi (cevap anahtarı ve tüm testler dahil).</summary>
public class QuestionDto
{
    public int Id { get; set; }
    public QuestionType Type { get; set; }
    public string Category { get; set; } = "";
    public string Text { get; set; } = "";
    public List<string> Options { get; set; } = new();
    /// <summary>Çoktan seçmeli: doğru şıkkın numarası ("0" = A, "1" = B ...). Klasik: kabul edilen cevaplar ("printf|printf()"). Kod: boş.</summary>
    public string CorrectAnswer { get; set; } = "";
    public double DefaultPoints { get; set; }

    // ===== Final: kod sorusu alanları =====
    public string StarterCode { get; set; } = "";
    public ComplexityClass ExpectedTimeComplexity { get; set; }
    public ComplexityClass ExpectedSpaceComplexity { get; set; }
    public ComplexityInputKind ComplexityInput { get; set; }
    public int TestWeight { get; set; }
    public int ComplexityWeight { get; set; }
    public List<TestCaseDto> TestCases { get; set; } = new();
}

/// <summary>Soru eklerken veya güncellerken eğitmen arayüzünün gönderdiği bilgi.</summary>
public class QuestionSaveRequest
{
    public QuestionType Type { get; set; }
    public string Category { get; set; } = "";
    public string Text { get; set; } = "";
    public List<string> Options { get; set; } = new();
    public string CorrectAnswer { get; set; } = "";
    public double DefaultPoints { get; set; } = 10;

    // ===== Final: sadece Type = Code iken dikkate alınır =====
    public string StarterCode { get; set; } = "";
    public ComplexityClass ExpectedTimeComplexity { get; set; }
    public ComplexityClass ExpectedSpaceComplexity { get; set; }
    public ComplexityInputKind ComplexityInput { get; set; }
    public int TestWeight { get; set; } = 70;
    public int ComplexityWeight { get; set; } = 30;
    /// <summary>Listedeki sıra, testin sırası olur.</summary>
    public List<TestCaseSaveRequest> TestCases { get; set; } = new();
}

/// <summary>Eğitmene gösterilen test senaryosu.</summary>
public class TestCaseDto
{
    public int Id { get; set; }
    public int OrderNo { get; set; }
    public string Input { get; set; } = "";
    public string ExpectedOutput { get; set; } = "";
    /// <summary>true: öğrenciye örnek olarak gösterilir. false: gizli test.</summary>
    public bool IsSample { get; set; }
}

/// <summary>Eğitmenin kaydederken gönderdiği test senaryosu.</summary>
public class TestCaseSaveRequest
{
    public string Input { get; set; } = "";
    public string ExpectedOutput { get; set; } = "";
    public bool IsSample { get; set; }
}