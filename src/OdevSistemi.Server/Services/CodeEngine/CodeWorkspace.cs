namespace OdevSistemi.Server.Services.CodeEngine;

/// <summary>
/// Her değerlendirme için ayrı, geçici bir klasör.
/// Öğrencinin kodu (main.c) ve derlenmiş programı (prog.exe) burada durur;
/// iş bitince (using bloğu kapanınca) klasör tamamen silinir.
/// Böylece öğrencilerin dosyaları birbirine karışmaz ve sunucu klasörü kirlenmez.
/// </summary>
public sealed class CodeWorkspace : IDisposable
{
    public string Dir { get; }

    public CodeWorkspace()
    {
        Dir = Path.Combine(Path.GetTempPath(), "OdevSistemi-Kod", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Dir);
    }

    public void Dispose()
    {
        // Program yeni kapandıysa Windows exe dosyasını kısa bir süre kilitli tutabilir: birkaç kez dene.
        for (int i = 0; i < 5; i++)
        {
            try
            {
                if (Directory.Exists(Dir))
                    Directory.Delete(Dir, recursive: true);
                return;
            }
            catch (IOException) { Thread.Sleep(100); }
            catch (UnauthorizedAccessException) { Thread.Sleep(100); }
        }
    }
}
