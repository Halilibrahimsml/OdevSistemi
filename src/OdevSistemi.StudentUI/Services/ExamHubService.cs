using Microsoft.AspNetCore.Http.Connections;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using OdevSistemi.Shared;
using OdevSistemi.Shared.Contracts;
using OdevSistemi.Shared.Dtos;

namespace OdevSistemi.StudentUI;


/// SignalR (ExamHub) bağlantısı: öğrenciyi sunucuya kaydeder, sınav paketini yakalar,
/// cevapları gönderir ve bağlantı durumunu bildirir.
/// Adres ve metot adları OdevSistemi.Shared'dan gelir (ServerInfo, HubEvents, HubMethods).

public class ExamHubService
{
    private HubConnection? _conn;
    private int _userId;
    private string _userName = "";

    public event Action<ExamPackage>? ExamReceived;
    public event Action? ExamEnded;
    /// Final (sınav kodu): sınav başladı, sorulardan önce kod isteniyor. Parametre: sınav adı.
    public event Action<string>? CodeRequired;
    ///"connected", "reconnecting" veya "closed"
    public event Action<string>? StateChanged;

    public async Task ConnectAsync(string baseUrl, string token, int userId, string userName)
    {
        await DisconnectAsync();
        _userId = userId;
        _userName = userName;

        var conn = new HubConnectionBuilder()
            .WithUrl(baseUrl + ServerInfo.HubPath, options =>   // http://IP:5000/hubs/exam
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
                options.SkipNegotiation = true;
                options.Transports = HttpTransportType.WebSockets;
            })
            .WithAutomaticReconnect(new[]
            {
                TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)
            })
            .Build();

        // Final: "Derle ve Çalıştır" birkaç saniye sürebilir; bu sırada bağlantı
        // zaman aşımına düşüp "kopmuş" sayılmasın (varsayılan 30 sn).
        conn.ServerTimeout = TimeSpan.FromMinutes(2);

        // Sunucu -> öğrenci: sınav paketi (doğru cevaplar sunucuda çıkarılmış olarak gelir)
        conn.On<StudentExamDto>(HubEvents.ReceiveExam, dto => ExamReceived?.Invoke(ExamPackage.FromDto(dto)));
        // Sunucu -> öğrenci: eğitmen sınavı bitirdi (parametresiz)
        conn.On(HubEvents.ExamEnded, () => ExamEnded?.Invoke());
        // Sunucu -> öğrenci: sınav başladı, önce sınav kodu girilmeli (Final)
        conn.On<string>(HubEvents.ExamCodeRequired, title => CodeRequired?.Invoke(title));

        conn.Reconnecting += _ => { StateChanged?.Invoke("reconnecting"); return Task.CompletedTask; };
        conn.Reconnected += async _ =>
        {
            // Yeniden bağlanınca ConnectionId değişir; sunucu bizi tanısın diye tekrar kayıt olmalıyız.
            // Aksi halde SubmitExam "Önce giriş yapmalısınız." diye reddeder.
            try { await conn.InvokeAsync(HubMethods.RegisterStudent); } catch { }
            StateChanged?.Invoke("connected");
        };
        conn.Closed += _ => { StateChanged?.Invoke("closed"); return Task.CompletedTask; };

        _conn = conn;
        await conn.StartAsync();

        // Öğrenciyi sunucuya tanıt. Kimlik (Id, ad) sunucuda giriş token'ından okunur, parametre gönderilmez.
        // Sınav zaten başlamışsa sunucu paketi hemen geri gönderir.
        await conn.InvokeAsync(HubMethods.RegisterStudent);
    }

    
    /// Cevapları hub üzerinden gönderir.
    /// null dönerse sunucuya ulaşılamadı demektir (tekrar denenebilir).
    /// Success=false dönerse sunucu gönderimi kesin olarak reddetti (Message içinde sebep).
  
    public async Task<SubmitResultDto?> SubmitAsync(SubmitExamDto dto)
    {
        var conn = _conn;
        if (conn is null || conn.State != HubConnectionState.Connected) return null;
        try
        {
            return await conn.InvokeAsync<SubmitResultDto>(HubMethods.SubmitExam, dto);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Final (sınav kodu): kodu sunucuya gönderir.
    /// "" dönerse kod doğru (sorular ExamReceived ile gelir), dolu dönerse ekranda gösterilecek hata mesajıdır.
    /// </summary>
    public async Task<string> JoinExamAsync(string code)
    {
        var conn = _conn;
        if (conn is null || conn.State != HubConnectionState.Connected)
            return "Sunucuya bağlı değilsin. Bağlantı gelince tekrar dene.";
        try
        {
            return await conn.InvokeAsync<string>(HubMethods.JoinExam, code) ?? "";
        }
        catch
        {
            return "Kod gönderilemedi. Bağlantını kontrol edip tekrar dene.";
        }
    }

    /// <summary>
    /// Final: "Derle ve Çalıştır". Sunucu kodu derler ve SADECE örnek testleri çalıştırır (puanı etkilemez).
    /// Sunucunun cevabı (CodeRunReportDto) ekranın kendi modeline (RunResult) çevrilir.
    /// </summary>
    public async Task<RunResult> RunCodeAsync(int questionId, string code)
    {
        var conn = _conn;
        if (conn is null || conn.State != HubConnectionState.Connected)
            return new RunResult { Message = "Sunucuya bağlı değilsin. Bağlantı gelince tekrar dene." };

        try
        {
            CodeRunReportDto r = await conn.InvokeAsync<CodeRunReportDto>(HubMethods.RunCode, questionId, code);
            return ToRunResult(r);
        }
        catch (HubException ex)
        {
            // Sunucunun HubException mesajı: "... HubException: Şu anda aktif bir sınav yok."
            string msg = ex.Message;
            int i = msg.LastIndexOf("HubException:", StringComparison.Ordinal);
            if (i >= 0) msg = msg[(i + "HubException:".Length)..].Trim();
            return new RunResult { Message = msg };
        }
        catch (Exception)
        {
            return new RunResult { Message = "Kod çalıştırılamadı. Bağlantını kontrol edip tekrar dene." };
        }
    }

    // gcc satırı: "C:\...\main.c:4:23: error: expected ';' before '}' token"
    private static readonly Regex GccLine = new(@"^.*?:(\d+):(\d+):\s*(fatal error|error|warning):\s*(.*)$", RegexOptions.Compiled);

    private static RunResult ToRunResult(CodeRunReportDto r)
    {
        var errors = new List<CompileError>();
        foreach (string line in (r.CompileOutput ?? "").Split('\n'))
        {
            Match m = GccLine.Match(line.TrimEnd('\r'));
            if (!m.Success) continue;
            errors.Add(new CompileError
            {
                Line = int.Parse(m.Groups[1].Value),
                Column = int.Parse(m.Groups[2].Value),
                Message = m.Groups[4].Value.Trim(),
                IsWarning = m.Groups[3].Value == "warning"
            });
        }

        return new RunResult
        {
            Compiled = r.Compiled,
            // Derleme başarısızsa sadece hatalar listelensin (uyarılar kalabalık yapmasın)
            Errors = r.Compiled ? errors : errors.Where(e => !e.IsWarning).ToList(),
            RawCompilerOutput = string.IsNullOrWhiteSpace(r.CompileOutput) ? null : r.CompileOutput,
            Tests = r.Tests.Select(t => new TestRun
            {
                OrderNo = t.OrderNo,
                Passed = t.Passed,
                Input = t.Input ?? "",
                ExpectedOutput = t.ExpectedOutput ?? "",
                ActualOutput = t.ActualOutput ?? "",
                TimeMs = (int)Math.Round(t.CpuMs),
                Error = t.Passed ? null : t.Message      // "Yanlış çıktı", "Süre aşıldı (2 sn)"...
            }).ToList(),
            Message = r.Compiled && r.TotalTests == 0 ? "Derlendi. Bu soruda örnek test yok." : null
        };
    }

    public async Task DisconnectAsync()
    {
        var conn = _conn;
        if (conn is null) return;
        _conn = null;
        try { await conn.StopAsync(); } catch { /* yoksay */ }
        await conn.DisposeAsync();
    }
}