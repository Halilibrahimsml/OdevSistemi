using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Highlighting;
using OdevSistemi.Shared.Contracts;

namespace OdevSistemi.StudentUI.Views;

public partial class MainWindow : Window
{
    // ---------- Servisler ----------
    private readonly ApiService _api = new();
    private readonly ExamHubService _hub = new();

    // ---------- Zamanlayıcılar ----------
    private readonly DispatcherTimer _examTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _lobbyTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    // Final: kod editöründe her tuşta diske yazmamak için yedek 2 sn gecikmeyle alınır.
    private readonly DispatcherTimer _backupTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    // ---------- Durum ----------
    private bool _demo;
    private string _userName = "";
    private int _userId;

    private ExamPackage? _exam;
    private readonly Dictionary<int, string> _answers = new();
    private readonly HashSet<int> _flags = new();
    private int _current;
    private DateTime _startedAt, _endAt, _lobbySince;
    private int _totalSec;
    private bool _submitted, _timeUp;

    // Gönderilmiş (veya sunucunun kesin reddettiği) sınavlar.
    // Yeniden bağlanınca sunucu aktif sınavı tekrar yollar; bunlar tekrar açılmasın.
    private readonly HashSet<int> _finishedExamIds = new();

    // Final: kod soruları için son "Çalıştır" sonuçları (soru değiştirip dönünce kaybolmasın)
    private readonly Dictionary<int, RunResult> _runResults = new();
    private bool _running;

    private List<ExamQuestion> Qs => _exam?.Questions ?? new List<ExamQuestion>();

    public MainWindow()
    {
        InitializeComponent();

        _examTimer.Tick += (_, _) => Tick();
        _backupTimer.Tick += (_, _) => { _backupTimer.Stop(); SaveBackup(); };
        _lobbyTimer.Tick += (_, _) =>
            LobbyWait.Text = Fmt((int)(DateTime.Now - _lobbySince).TotalSeconds);

        // SignalR olayları arka plan thread'inden gelir, arayüze UI thread'inde dokunulmalı.
        _hub.ExamReceived += exam => Dispatcher.UIThread.Post(() =>
        {
            if (_finishedExamIds.Contains(exam.ExamId)) return;   // zaten gönderildi, tekrar açma
            CodePanel.IsVisible = false;
            StartExam(exam);
        });
        _hub.ExamEnded += () => Dispatcher.UIThread.Post(() =>
        {
            CodePanel.IsVisible = false;
            if (_exam != null && !_submitted) _ = SubmitAsync(false);
        });
        // Final (sınav kodu): sınav başladı, sorulardan önce kod isteniyor.
        _hub.CodeRequired += title => Dispatcher.UIThread.Post(() => ShowCodePanel(title));
        TxtCode.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await JoinExamAsync(); };
        _hub.StateChanged += state => Dispatcher.UIThread.Post(() => SetPill(state));

        TxtPass.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await LoginAsync(); };
    }

    // =====================================================================
    //  Yardımcılar
    // =====================================================================
    private static string Fmt(int sec)
    {
        sec = Math.Max(0, sec);
        return $"{sec / 60:00}:{sec % 60:00}";
    }

    private void Show(Control panel)
    {
        foreach (var p in new Control[] { LoginPanel, LobbyPanel, ExamPanel, DonePanel })
            p.IsVisible = p == panel;
    }

    private void SetPill(string state)
    {
        (string text, string bg, string fg) = state switch
        {
            "reconnecting" => ("Bağlantı koptu, yeniden bağlanılıyor…", "#FEF3C7", "#D97706"),
            "closed" => ("Bağlantı kesildi", "#FEE2E2", "#DC2626"),
            "demo" => ("Demo modu", "#D1FAE5", "#059669"),
            _ => ("Bağlı", "#D1FAE5", "#059669")
        };
        PillText.Text = text;
        PillText.Foreground = Brush.Parse(fg);
        PillDot.Fill = Brush.Parse(fg);
        PillBorder.Background = Brush.Parse(bg);
    }

    // =====================================================================
    //  1) Giriş
    // =====================================================================
    private async void OnLogin(object? sender, RoutedEventArgs e) => await LoginAsync();

    private async Task LoginAsync()
    {
        LoginError.Text = "";
        var ip = TxtIp.Text?.Trim() ?? "";
        var user = TxtUser.Text?.Trim() ?? "";
        var pass = TxtPass.Text ?? "";

        if (ip == "" || user == "" || pass == "")
        {
            LoginError.Text = "IP adresi, kullanıcı adı ve şifre gerekli.";
            return;
        }

        BtnLogin.IsEnabled = false;
        _demo = false;
        _api.SetServer(ip);

        var (res, data) = await _api.LoginAsync(user, pass);

        if (res.Status == 0)
            LoginError.Text = "Sunucuya ulaşılamadı. IP adresini ve aynı ağda olduğunu kontrol et.";
        else if (res.Status is 400 or 401)
            LoginError.Text = res.Error ?? "Öğrenci numarası veya şifre hatalı.";
        else if (res.Status == 403)   // rol kontrolü: eğitmen hesabıyla öğrenci uygulamasına girilemez
            LoginError.Text = res.Error ?? "Bu uygulamaya sadece öğrenciler giriş yapabilir.";
        else if (!res.Ok || data is null)
            LoginError.Text = $"Sunucu hatası ({res.Status}). Eğitmene haber ver.";
        else
        {
            // Hub'a kayıtta veritabanındaki kullanıcı Id'si kullanılır (öğrenci numarası değil).
            _userId = data.User.Id;
            _userName = string.IsNullOrWhiteSpace(data.User.FullName) ? user : data.User.FullName;
            try
            {
                await _hub.ConnectAsync(_api.BaseUrl, _api.Token, _userId, _userName);
                if (!TryResume()) EnterLobby();
            }
            catch (Exception ex)
            {
                LoginError.Text = "Giriş yapıldı ama sınav bağlantısı kurulamadı: " + ex.Message;
            }
        }

        BtnLogin.IsEnabled = true;
    }

    private void OnDemo(object? sender, RoutedEventArgs e)
    {
        _demo = true;
        _userId = 0;
        _userName = "Demo Öğrenci";
        EnterLobby();
    }

    // =====================================================================
    //  2) Lobi
    // =====================================================================
    private void EnterLobby()
    {
        LobbyName.Text = $"Merhaba, {_userName}";
        LobbyServer.Text = _demo ? "Demo modu" : _api.BaseUrl.Replace("http://", "");
        SetPill(_demo ? "demo" : "connected");
        BtnDemoExam.IsVisible = _demo;
        _lobbySince = DateTime.Now;
        LobbyWait.Text = "00:00";
        _lobbyTimer.Start();
        Show(LobbyPanel);
    }

    // =====================================================================
    //  Final: sınav kodu
    // =====================================================================
    private void ShowCodePanel(string examTitle)
    {
        if (_exam != null && !_submitted) return;   // zaten sınavın içindeyiz

        CodeTitle.Text = $"Sınav başladı: {examTitle}";
        TxtCode.Text = "";
        CodeError.Text = "";
        BtnJoin.IsEnabled = true;
        CodePanel.IsVisible = true;

        // Önceki sınavın sonuç ekranındaysa lobiye al (giriş ekranındaysa giriş bitince lobi zaten açılır)
        if (!LoginPanel.IsVisible && !LobbyPanel.IsVisible) EnterLobby();
        TxtCode.Focus();
    }

    private async void OnJoinExam(object? sender, RoutedEventArgs e) => await JoinExamAsync();

    private async Task JoinExamAsync()
    {
        string code = (TxtCode.Text ?? "").Trim();
        if (code.Length == 0) { CodeError.Text = "Sınav kodunu yaz."; return; }

        BtnJoin.IsEnabled = false;
        CodeError.Text = "";
        string error = await _hub.JoinExamAsync(code);
        BtnJoin.IsEnabled = true;

        if (error.Length > 0) { CodeError.Text = error; return; }
        CodePanel.IsVisible = false;   // kod doğru: sorular ExamReceived ile gelir, sınav ekranı açılır
    }

    private async void OnLogout(object? sender, RoutedEventArgs e)
    {
        CodePanel.IsVisible = false;
        _lobbyTimer.Stop();
        await _hub.DisconnectAsync();
        _exam = null;
        Show(LoginPanel);
    }

    // =====================================================================
    //  3) Sınav
    // =====================================================================
    private void StartExam(ExamPackage exam, ExamBackupData? restore = null)
    {
        if (_exam != null && !_submitted) return;   // devam eden sınav varken yenisini alma

        // Aynı sınavın yedeği varsa (uygulama kapanıp açıldıysa) kaldığı yerden devam et.
        // Veritabanı sıfırlanınca sınav numaraları 1'den yeniden başlar; eski bir sınavın yedeği
        // yeni sınava karışmasın diye numara + başlık + sorular + süre birlikte kontrol edilir.
        if (restore is null && !_demo)
        {
            var b = ExamBackup.Load(_userId);
            if (b != null)
            {
                if (IsBackupOf(b, exam)) restore = b;
                else ExamBackup.Archive(_userId, b.ExamId);   // başka sınava ait: silme, kenara al
            }
        }

        _lobbyTimer.Stop();
        _exam = exam;
        _answers.Clear();
        _flags.Clear();
        _runResults.Clear();
        _current = 0;
        _submitted = false;
        _timeUp = false;
        _startedAt = DateTime.Now;
        _totalSec = Math.Max(1, exam.RemainingSeconds ?? exam.DurationMinutes * 60);
        _endAt = _startedAt.AddSeconds(_totalSec);

        if (restore != null)
        {
            foreach (var kv in restore.Answers) _answers[kv.Key] = kv.Value;
            foreach (var f in restore.Flags) _flags.Add(f);
            _current = Math.Clamp(restore.Current, 0, Math.Max(0, Qs.Count - 1));
            _totalSec = Math.Max(1, restore.TotalSec);
            _endAt = restore.EndAtUtc.ToLocalTime();           // süre sıfırlanmaz, kaldığı yerden akar
            _startedAt = _endAt.AddSeconds(-_totalSec);
        }
        SaveBackup();

        ExamTitle.Text = exam.Title;
        BtnFinish.IsEnabled = true;
        RenderNav();
        RenderQuestion();
        UpdateProgress();

        WindowState = WindowState.FullScreen;
        Topmost = true;
        Show(ExamPanel);

        _examTimer.Start();
        Tick();
    }

    // ---------- Yerel yedek ----------
    private void SaveBackup()
    {
        if (_demo || _exam is null || _submitted) return;
        ExamBackup.Save(new ExamBackupData
        {
            UserId = _userId,
            ExamId = _exam.ExamId,
            EndAtUtc = _endAt.ToUniversalTime(),
            TotalSec = _totalSec,
            Current = _current,
            Exam = _exam,
            Answers = new Dictionary<int, string>(_answers),
            Flags = _flags.ToList()
        });
    }

    /// Giriş sonrası: bu öğrenciye ait yarım kalmış sınav yedeği varsa sınavı geri açar.
    private bool TryResume()
    {
        if (_demo) return false;
        var b = ExamBackup.Load(_userId);
        if (b is null) return false;

        // Süresi bitmiş eski bir sınavın yedeği: açma (açılırsa hemen boş/eski cevapla gönderilir).
        // Yedek silinmez, kenara alınır; sunucu aktif sınav varsa onu zaten gönderecek.
        if (b.EndAtUtc <= DateTime.UtcNow)
        {
            ExamBackup.Archive(_userId, b.ExamId);
            return false;
        }

        StartExam(b.Exam, b);
        return true;
    }

    /// Yedek gerçekten bu sınava mı ait? (numara, başlık, soru listesi aynı ve süresi bitmemiş)
    private static bool IsBackupOf(ExamBackupData b, ExamPackage exam)
    {
        if (b.ExamId != exam.ExamId || b.Exam.Title != exam.Title) return false;
        if (b.EndAtUtc <= DateTime.UtcNow) return false;
        var a = b.Exam.Questions.Select(q => q.Id).OrderBy(i => i);
        var c = exam.Questions.Select(q => q.Id).OrderBy(i => i);
        return a.SequenceEqual(c);
    }

    private void Tick()
    {
        double leftMs = (_endAt - DateTime.Now).TotalMilliseconds;
        int left = (int)Math.Ceiling(leftMs / 1000);
        TimerText.Text = Fmt(left);

        bool warn = left <= 300 && left > 60;
        bool danger = left <= 60;
        TimerBorder.Background = Brush.Parse(danger ? "#DC2626" : warn ? "#EA580C" : "#334155");
        TimeBar.Foreground = Brush.Parse(danger ? "#DC2626" : warn ? "#EA580C" : "#94A3B8");
        TimeBar.Value = Math.Clamp(leftMs / (_totalSec * 1000.0) * 100, 0, 100);

        if (left <= 0) _ = SubmitAsync(true);
    }

    // ---------- Soru paneli (numaralar) ----------
    private void RenderNav()
    {
        NavPanel.Children.Clear();
        for (int i = 0; i < Qs.Count; i++)
        {
            var q = Qs[i];
            bool answered = _answers.ContainsKey(q.Id);
            bool flagged = _flags.Contains(q.Id);
            bool cur = i == _current;

            var item = new Border
            {
                Width = 42,
                Height = 42,
                Margin = new Thickness(0, 0, 8, 8),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(flagged ? 3 : 2),
                Background = Brush.Parse(cur ? "White" : answered ? "#DCFCE7" : "#334155"),
                BorderBrush = Brush.Parse(flagged ? "#F59E0B" : cur ? "White" : answered ? "#DCFCE7" : "#334155"),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new TextBlock
                {
                    Text = (i + 1).ToString(),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = Brush.Parse(cur ? "#1E293B" : answered ? "#166534" : "White")
                }
            };
            int idx = i;
            item.PointerPressed += (_, _) => GoTo(idx);
            NavPanel.Children.Add(item);
        }
    }

    private void GoTo(int i)
    {
        if (i < 0 || i >= Qs.Count) return;
        _current = i;
        RenderNav();
        RenderQuestion();
        QScroll.ScrollToHome();
        SaveBackup();
    }

    // ---------- Aktif soru ----------
    private void RenderQuestion()
    {
        var q = Qs[_current];
        QArea.Children.Clear();

        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 0, 0, 14) };
        head.Children.Add(new TextBlock
        {
            Text = $"Soru {_current + 1} / {Qs.Count}",
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        });
        head.Children.Add(new Border
        {
            Background = Brush.Parse("#F1F5F9"),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(11, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = $"{q.Points:0.##} puan", Foreground = Brush.Parse("#334155"), FontWeight = FontWeight.SemiBold, FontSize = 13 }
        });
        QArea.Children.Add(head);

        QArea.Children.Add(new TextBlock
        {
            Text = q.Text,
            FontSize = 17,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 740,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 22)
        });

        if (q.Type == "MultipleChoice")
        {
            foreach (var o in q.Options)
                QArea.Children.Add(BuildOption(q, o));
        }
        else if (q.IsCode)
        {
            BuildCodeArea(q);
        }
        else
        {
            _answers.TryGetValue(q.Id, out var saved);
            var tb = new TextBox
            {
                Text = saved ?? "",
                Watermark = "Cevabını buraya yaz",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 220,
                FontSize = 15,
                MaxWidth = 800,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            var count = new TextBlock
            {
                Text = $"{tb.Text?.Length ?? 0} karakter",
                Foreground = Brush.Parse("Gray"),
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Right,
                MaxWidth = 800,
                Margin = new Thickness(0, 6, 0, 0)
            };
            tb.TextChanged += (_, _) =>
            {
                var t = tb.Text ?? "";
                if (string.IsNullOrWhiteSpace(t)) _answers.Remove(q.Id); else _answers[q.Id] = t;
                count.Text = $"{t.Length} karakter";
                RefreshStatus();
            };
            QArea.Children.Add(tb);
            QArea.Children.Add(count);
        }

        BtnPrev.IsEnabled = _current > 0;
        BtnNext.IsEnabled = _current < Qs.Count - 1;
        UpdateFlagButton();
    }

    // ---------- Final: kod sorusu (editör + örnek testler) ----------
    private void BuildCodeArea(ExamQuestion q)
    {
        _answers.TryGetValue(q.Id, out var saved);
        string starter = string.IsNullOrEmpty(q.StarterCode) ? ExamPackage.DefaultCTemplate : q.StarterCode;

        var editor = new TextEditor
        {
            Text = saved ?? starter,
            ShowLineNumbers = true,
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace"),
            FontSize = 14,
            Height = 360,
            Padding = new Thickness(6),
            Background = Brushes.White,
            SyntaxHighlighting = HighlightingManager.Instance.GetDefinitionByExtension(".c")
        };
        editor.Options.ConvertTabsToSpaces = true;
        editor.Options.IndentationSize = 4;

        var editorBorder = new Border
        {
            BorderBrush = Brush.Parse("#E2E8F0"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            MaxWidth = 800,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Child = editor
        };

        var info = new TextBlock
        {
            Text = "C dilinde yaz. Girdiyi scanf ile oku, sonucu printf ile yazdır.",
            Foreground = Brush.Parse("Gray"),
            FontSize = 13,
            Margin = new Thickness(0, 6, 0, 0)
        };

        editor.TextChanged += (_, _) =>
        {
            var t = editor.Text ?? "";
            // Şablon hiç değiştirilmediyse soru "boş" sayılır.
            if (string.IsNullOrWhiteSpace(t) || t.Trim() == starter.Trim()) _answers.Remove(q.Id);
            else _answers[q.Id] = t;
            RenderNav();
            UpdateProgress();
            ScheduleBackup();
        };

        QArea.Children.Add(editorBorder);
        QArea.Children.Add(info);

        // ----- Çalıştır butonu + sonuç paneli -----
        var runButton = new Button { Content = "▶  Derle ve Çalıştır", Classes = { "accent" } };
        var runStatus = new TextBlock { Foreground = Brush.Parse("Gray"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        var resultPanel = new StackPanel { Spacing = 8, Margin = new Thickness(0, 10, 0, 0), MaxWidth = 800, HorizontalAlignment = HorizontalAlignment.Stretch };

        QArea.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Margin = new Thickness(0, 12, 0, 0),
            Children = { runButton, runStatus }
        });
        QArea.Children.Add(resultPanel);

        if (_runResults.TryGetValue(q.Id, out var last))
        {
            RenderRunResult(resultPanel, last, editor);
            runStatus.Text = RunSummary(last);
        }

        runButton.Click += async (_, _) =>
        {
            if (_running || _submitted) return;
            _running = true;
            runButton.IsEnabled = false;
            runStatus.Text = "Derleniyor ve çalıştırılıyor…";
            try
            {
                var r = await RunCodeAsync(q, editor.Text ?? "");
                _runResults[q.Id] = r;
                RenderRunResult(resultPanel, r, editor);
                runStatus.Text = RunSummary(r);
            }
            catch (Exception ex)
            {
                runStatus.Text = "Çalıştırılamadı: " + ex.Message;
            }
            finally
            {
                await Task.Delay(1500);   // arka arkaya basılıp sunucu yorulmasın
                _running = false;
                runButton.IsEnabled = !_submitted;
            }
        };

        // Örnek testler (sunucu gönderiyorsa)
        if (q.SampleTests.Count > 0 || q.HiddenTestCount > 0)
        {
            QArea.Children.Add(new TextBlock
            {
                Text = "Örnek testler",
                FontSize = 16,
                FontWeight = FontWeight.Bold,
                Margin = new Thickness(0, 18, 0, 8)
            });

            for (int i = 0; i < q.SampleTests.Count; i++)
                QArea.Children.Add(BuildSampleTest(i + 1, q.SampleTests[i]));

            QArea.Children.Add(new TextBlock
                {
                    Text = q.HiddenTestCount > 0
                        ? $"Ayrıca {q.HiddenTestCount} gizli test var; gönderimden sonra çalıştırılır."
                        : "Sınavı gönderdiğinde kodun gizli testlerle de denenir ve karmaşıklığı ölçülür.",
                    Foreground = Brush.Parse("Gray"),
                    FontSize = 13,
                    Margin = new Thickness(0, 4, 0, 0)
                });
        }
    }

    /// "Çalıştır" isteğini yapar: demoda sahte sonuç, gerçek sınavda sunucudaki derleme motoru.
    private async Task<RunResult> RunCodeAsync(ExamQuestion q, string code)
    {
        if (_demo) return await DemoCodeRunner.RunAsync(q, code);
        return await _hub.RunCodeAsync(q.Id, code);
    }

    private static string RunSummary(RunResult r)
    {
        if (!r.Compiled && r.Errors.Count == 0) return "";
        if (!r.Compiled) return $"{r.Errors.Count(e => !e.IsWarning)} derleme hatası";
        if (r.Tests.Count == 0) return "Derlendi";
        return $"{r.Tests.Count(t => t.Passed)} / {r.Tests.Count} örnek test geçti";
    }

    private void RenderRunResult(StackPanel panel, RunResult r, TextEditor editor)
    {
        panel.Children.Clear();

        TextBlock Mono(string text) => new()
        {
            Text = string.IsNullOrEmpty(text) ? "(boş)" : text,
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace"),
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap
        };

        if (!string.IsNullOrEmpty(r.Message))
            panel.Children.Add(new Border
            {
                Background = Brush.Parse("#FEF3C7"),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8),
                Child = new TextBlock { Text = r.Message, Foreground = Brush.Parse("#92400E"), TextWrapping = TextWrapping.Wrap }
            });

        // Derleme hataları: tıklayınca editörde o satıra gider
        if (!r.Compiled && (r.Errors.Count > 0 || !string.IsNullOrEmpty(r.RawCompilerOutput)))
        {
            panel.Children.Add(new TextBlock { Text = "Derleme hataları", FontWeight = FontWeight.Bold, Foreground = Brush.Parse("#DC2626") });
            foreach (var e in r.Errors)
            {
                var row = new Border
                {
                    Background = Brush.Parse(e.IsWarning ? "#FEF3C7" : "#FEE2E2"),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 8),
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Child = new TextBlock
                    {
                        Text = (e.Line > 0 ? $"Satır {e.Line}" + (e.Column > 0 ? $":{e.Column}" : "") + "  " : "") + e.Message,
                        FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace"),
                        FontSize = 13,
                        TextWrapping = TextWrapping.Wrap
                    }
                };
                int line = e.Line;
                row.PointerPressed += (_, _) => GoToLine(editor, line);
                panel.Children.Add(row);
            }
            if (r.Errors.Count == 0 && !string.IsNullOrEmpty(r.RawCompilerOutput))
                panel.Children.Add(new Border
                {
                    Background = Brush.Parse("#F1F5F9"),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12),
                    Child = Mono(r.RawCompilerOutput!)
                });
            return;
        }

        if (!r.Compiled) return;

        // Test sonuçları
        foreach (var t in r.Tests)
        {
            var body = new StackPanel { Spacing = 6 };
            body.Children.Add(new TextBlock
            {
                Text = (t.Passed ? "✓  " : "✗  ") + $"Örnek {t.OrderNo} – " + (t.Passed ? "geçti" : "kaldı") + (t.TimeMs > 0 ? $"  ({t.TimeMs} ms)" : ""),
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush.Parse(t.Passed ? "#166534" : "#991B1B")
            });
            if (!t.Passed)
            {
                if (!string.IsNullOrEmpty(t.Error))
                    body.Children.Add(new TextBlock { Text = t.Error, Foreground = Brush.Parse("#991B1B") });
                body.Children.Add(new TextBlock { Text = "Girdi", Foreground = Brush.Parse("Gray"), FontSize = 12 });
                body.Children.Add(Mono(t.Input));
                body.Children.Add(new TextBlock { Text = "Beklenen çıktı", Foreground = Brush.Parse("Gray"), FontSize = 12 });
                body.Children.Add(Mono(t.ExpectedOutput));
                body.Children.Add(new TextBlock { Text = "Senin çıktın", Foreground = Brush.Parse("Gray"), FontSize = 12 });
                body.Children.Add(Mono(t.ActualOutput));
            }
            panel.Children.Add(new Border
            {
                Background = Brush.Parse(t.Passed ? "#DCFCE7" : "#FEE2E2"),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8),
                Child = body
            });
        }
    }

    private static void GoToLine(TextEditor editor, int line)
    {
        if (line < 1 || line > editor.Document.LineCount) return;
        editor.TextArea.Caret.Line = line;
        editor.TextArea.Caret.Column = 1;
        editor.ScrollToLine(line);
        editor.TextArea.Focus();
    }

    private static Border BuildSampleTest(int no, SampleTest t)
    {
        TextBlock Mono(string text) => new()
        {
            Text = string.IsNullOrEmpty(text) ? "(boş)" : text,
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace"),
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap
        };
        TextBlock Label(string text) => new()
        {
            Text = text,
            Foreground = Brush.Parse("Gray"),
            FontSize = 12,
            Margin = new Thickness(0, 0, 0, 4)
        };

        var input = new StackPanel { Children = { Label("Girdi"), Mono(t.Input) } };
        var output = new StackPanel { Children = { Label("Beklenen çıktı"), Mono(t.ExpectedOutput) } };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*") };
        Grid.SetColumn(input, 0);
        Grid.SetColumn(output, 2);
        grid.Children.Add(input);
        grid.Children.Add(output);

        return new Border
        {
            Background = Brush.Parse("#F1F5F9"),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 8),
            MaxWidth = 800,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Child = new StackPanel
            {
                Spacing = 8,
                Children = { new TextBlock { Text = $"Örnek {no}", FontWeight = FontWeight.SemiBold }, grid }
            }
        };
    }

    /// Yedeği hemen değil, yazma durduktan 2 sn sonra al.
    private void ScheduleBackup()
    {
        _backupTimer.Stop();
        _backupTimer.Start();
    }

    private Border BuildOption(ExamQuestion q, ExamOption o)
    {
        bool sel = _answers.TryGetValue(q.Id, out var a) && a == o.Key;

        var key = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(8),
            Background = Brush.Parse(sel ? "#1E293B" : "#F1F5F9"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 0),
            Child = new TextBlock
            {
                Text = o.Key,
                FontWeight = FontWeight.Bold,
                Foreground = Brush.Parse(sel ? "White" : "#1E293B"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        var text = new TextBlock { Text = o.Text, FontSize = 15, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(key, 0);
        Grid.SetColumn(text, 1);
        row.Children.Add(key);
        row.Children.Add(text);

        var card = new Border
        {
            Padding = new Thickness(16, 13),
            Margin = new Thickness(0, 0, 0, 10),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(2),
            Background = Brush.Parse(sel ? "#F1F5F9" : "White"),
            BorderBrush = Brush.Parse(sel ? "#1E293B" : "#E2E8F0"),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = row
        };
        card.PointerPressed += (_, _) => SelectOption(q, o.Key);
        return card;
    }

    private void SelectOption(ExamQuestion q, string key)
    {
        _answers[q.Id] = key;
        RenderQuestion();
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        RenderNav();
        UpdateProgress();
        SaveBackup();
    }

    private void UpdateProgress() =>
        ExamProgress.Text = $"{_answers.Count} / {Qs.Count} soru cevaplandı";

    // ---------- Önceki / Sonraki / İşaretle ----------
    private void OnPrev(object? sender, RoutedEventArgs e) => GoTo(_current - 1);
    private void OnNext(object? sender, RoutedEventArgs e) => GoTo(_current + 1);

    private void OnFlag(object? sender, RoutedEventArgs e)
    {
        var q = Qs[_current];
        if (!_flags.Add(q.Id)) _flags.Remove(q.Id);
        RenderNav();
        UpdateFlagButton();
        SaveBackup();
    }

    private void UpdateFlagButton()
    {
        bool on = _flags.Contains(Qs[_current].Id);
        BtnFlag.Content = on ? "İşareti kaldır" : "Sonra bak";
        BtnFlag.Foreground = Brush.Parse(on ? "#D97706" : "#1E293B");
    }

    // ---------- Klavye kısayolları ----------
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _exam is null || _submitted || !ExamPanel.IsVisible || ModalOverlay.IsVisible) return;
        if (FocusManager?.GetFocusedElement() is TextBox or TextArea) return;   // yazı kutusu / kod editörü

        if (e.Key == Key.Right) GoTo(_current + 1);
        else if (e.Key == Key.Left) GoTo(_current - 1);
        else
        {
            var k = e.Key.ToString();
            var q = Qs[_current];
            if (k.Length == 1 && q.Type == "MultipleChoice" && q.Options.Any(o => o.Key == k))
                SelectOption(q, k);
        }
    }

    // =====================================================================
    //  4) Bitirme ve gönderim
    // =====================================================================
    private void OnFinish(object? sender, RoutedEventArgs e)
    {
        int blank = Qs.Count - _answers.Count;
        var parts = new List<string>();
        if (blank > 0) parts.Add($"{blank} soru boş.");
        if (_flags.Count > 0) parts.Add($"{_flags.Count} soruyu \"sonra bak\" diye işaretledin.");
        parts.Add("Gönderdikten sonra cevaplarını değiştiremezsin.");
        ModalText.Text = string.Join(" ", parts);
        ModalOverlay.IsVisible = true;
    }

    private void OnModalCancel(object? sender, RoutedEventArgs e) => ModalOverlay.IsVisible = false;
    private async void OnModalOk(object? sender, RoutedEventArgs e) => await SubmitAsync(false);

    private async Task SubmitAsync(bool timeUp)
    {
        if (_submitted || _exam is null) return;
        _submitted = true;
        _timeUp = timeUp;
        _examTimer.Stop();
        _backupTimer.Stop();
        ModalOverlay.IsVisible = false;
        BtnFinish.IsEnabled = false;

        WindowState = WindowState.Normal;
        Topmost = false;

        DoneError.Text = "";
        DoneFacts.IsVisible = false;
        BtnRetry.IsVisible = false;
        BtnBack.IsVisible = false;
        SetDone("sending", timeUp ? "Süre doldu" : "Sınavınız gönderiliyor…",
                "Cevapların gönderiliyor. Lütfen bu pencereyi kapatma.");
        Show(DonePanel);

        await SendAnswersAsync();
    }

    private async Task SendAnswersAsync()
    {
        if (_exam is null) return;
        BtnRetry.IsVisible = false;
        BtnBack.IsVisible = false;
        DoneError.Text = "";

        SubmitResultDto? res;
        if (_demo)
        {
            await Task.Delay(700);
            res = new SubmitResultDto(true, "Demo: cevaplar alındı.");
        }
        else
        {
            // Tüm sorular gönderilir; boş bırakılanların cevabı null (sunucu 0 puan verir).
            // Çoktan seçmelide şık harfi ("A", "B"...) gider; puanlama harfi kabul ediyor.
            var dto = new SubmitExamDto(
                _exam.ExamId,
                Qs.Select(q => new AnswerDto(q.Id, _answers.TryGetValue(q.Id, out var a) ? a : null)).ToList());
            res = await _hub.SubmitAsync(dto);
        }

        // Daha önce gönderilmiş (ör. bağlantı koptuğu an cevap sunucuya ulaşmıştı) -> başarılı say.
        bool alreadySent = res is { Success: false } &&
                           res.Message.Contains("zaten", StringComparison.OrdinalIgnoreCase);

        if (res is { Success: true } || alreadySent)
        {
            if (!_demo) ExamBackup.Delete(_userId);
            _finishedExamIds.Add(_exam.ExamId);

            string text = alreadySent
                ? "Bu sınavı daha önce göndermiştin, cevapların eğitmende kayıtlı."
                : "Cevapların eğitmene ulaştı. Artık bu pencereyi kapatabilirsin.";
            if (AppConfig.ShowScore && !alreadySent && res?.Score is double score && res.MaxScore is double max)
                text += $" Puanın: {score:0.##} / {max:0.##}";
            else if (!alreadySent && !_demo && res is { Score: null } && !string.IsNullOrEmpty(res.Message))
                text = res.Message;   // ör. "Kod sorularınız değerlendiriliyor; puanınız birkaç dakika içinde kesinleşecek."

            SetDone(_timeUp ? "time" : "ok",
                    _timeUp ? "Süre doldu, cevapların gönderildi" : "Sınavınız gönderildi",
                    text);
            DoneAnswered.Text = $"{_answers.Count} / {Qs.Count}";
            int used = (int)Math.Min((DateTime.Now - _startedAt).TotalSeconds, _totalSec);
            DoneUsed.Text = Fmt(used);
            DoneFacts.IsVisible = true;
            BtnBack.IsVisible = true;
        }
        else if (res is null)
        {
            // Sunucuya ulaşılamadı: yedek duruyor, tekrar denenebilir.
            SetDone("fail", "Cevaplar gönderilemedi", "Cevapların bu bilgisayarda duruyor.");
            DoneError.Text = "Sunucuya ulaşılamıyor. Ağ bağlantını kontrol edip tekrar dene.";
            BtnRetry.IsVisible = true;
        }
        else
        {
            // Sunucu kesin olarak reddetti (süre doldu, sınav aktif değil...): yedek arşivlenir.
            if (!_demo) ExamBackup.Archive(_userId, _exam.ExamId);
            _finishedExamIds.Add(_exam.ExamId);
            SetDone("fail", "Cevaplar kabul edilmedi", "Cevapların bu bilgisayarda yedeklendi.");
            DoneError.Text = $"{res.Message} Eğitmene haber ver.";
            BtnBack.IsVisible = true;
        }
    }

    private void SetDone(string kind, string title, string text)
    {
        (string glyph, string bg, string fg) = kind switch
        {
            "ok" => ("✓", "#D1FAE5", "#059669"),
            "time" => ("!", "#FEF3C7", "#D97706"),
            "fail" => ("!", "#FEE2E2", "#DC2626"),
            _ => ("…", "#F1F5F9", "#1E293B")
        };
        DoneIconText.Text = glyph;
        DoneIconText.Foreground = Brush.Parse(fg);
        DoneIcon.Background = Brush.Parse(bg);
        DoneTitle.Text = title;
        DoneText.Text = text;
    }

    private async void OnRetry(object? sender, RoutedEventArgs e) => await SendAnswersAsync();

    private void OnBack(object? sender, RoutedEventArgs e)
    {
        _exam = null;
        _submitted = false;
        EnterLobby();
    }

    // =====================================================================
    //  Demo
    // =====================================================================
    private void OnDemoExam(object? sender, RoutedEventArgs e)
    {
        ExamQuestion Mc(int id, string text, string[] options, double points = 10) => new()
        {
            Id = id,
            Type = "MultipleChoice",
            Text = text,
            Points = points,
            Options = options.Select((t, i) => new ExamOption { Key = "ABCDE"[i].ToString(), Text = t }).ToList()
        };
        ExamQuestion Classic(int id, string text, double points) => new()
        {
            Id = id,
            Type = "Classic",
            Text = text,
            Points = points
        };
        ExamQuestion Code(int id, string text, double points, string starter, params (string In, string Out)[] samples) => new()
        {
            Id = id,
            Type = "Code",
            Text = text,
            Points = points,
            StarterCode = starter,
            SampleTests = samples.Select(s => new SampleTest { Input = s.In, ExpectedOutput = s.Out }).ToList(),
            HiddenTestCount = 3
        };

        StartExam(new ExamPackage
        {
            ExamId = 0,
            Title = "Örnek Sınav: Ağ ve Programlama Temelleri",
            DurationMinutes = 5,
            Questions = new List<ExamQuestion>
            {
                Mc(1, "HTTP protokolünün varsayılan portu hangisidir?", new[] { "21", "80", "443", "3306" }),
                Mc(2, "Aşağıdakilerden hangisi gerçek zamanlı iletişim kütüphanesidir?", new[] { "SignalR", "SQLite", "Dapper" }),
                Mc(3, "Bir yerel ağda cihazları birbirinden ayıran adres hangisidir?", new[] { "IP adresi", "Dosya adı", "Port numarası", "Dizin yolu" }),
                Mc(4, "Sunucunun tüm ağ arayüzlerini dinlemesi için hangi adres kullanılır?", new[] { "127.0.0.1", "0.0.0.0", "255.255.255.255", "localhost" }),
                Mc(5, "Dizi içinde ardışık arama (linear search) algoritmasının zaman karmaşıklığı nedir?", new[] { "O(1)", "O(log n)", "O(n)", "O(n²)" }),
                Mc(6, "Sıralı bir dizide ikili arama (binary search) karmaşıklığı nedir?", new[] { "O(n)", "O(log n)", "O(n log n)", "O(1)" }),
                Mc(7, "C dilinde bir değişkenin bellek adresini veren operatör hangisidir?", new[] { "*", "&", "->", "%" }, 5),
                Classic(8, "WebSocket ile klasik HTTP isteği arasındaki farkı iki cümleyle açıkla.", 15),
                Classic(9, "Bir sunucunun belirlenen sınav süresi bittikten sonra gelen cevapları reddetmesi neden gereklidir?", 15),
                Classic(10, "O(n) ve O(n²) karmaşıklığa sahip iki algoritmayı kısaca karşılaştır. Girdi 10 kat büyürse çalışma süreleri yaklaşık kaç kat artar?", 20),
                Code(11, "Klavyeden bir n sayısı okuyun ve 1'den n'e kadar olan sayıların toplamını yazdırın.", 30,
                     "#include <stdio.h>\n\nint main() {\n    int n;\n    scanf(\"%d\", &n);\n    // kodunuzu buraya yazın\n    return 0;\n}\n",
                     ("5", "15"), ("10", "55"))
            }
        });
    }
}