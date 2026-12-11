using System.Text;

namespace Scrimshot.Core;

/// <summary>Basit, iş parçacığı güvenli dosya günlüğü (1 MB'ı aşınca bir kez döndürülür).</summary>
public static class Log
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly object Sync = new();

    /// <summary>Günlük dosyası. Atanmadıysa günlük yazılmaz (ör. birim testleri).</summary>
    public static string? FilePath { get; set; }

    /// <summary>true ise satırlar standart hata akışına da yazılır (Linux'ta terminalden çalıştırırken).</summary>
    public static bool EchoToStderr { get; set; }

    public static void Info(string message) => Write("INFO ", message, null);

    public static void Warn(string message, Exception? ex = null) => Write("WARN ", message, ex);

    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            var line = new StringBuilder()
                .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
                .Append(" [").Append(level).Append("] ")
                .Append(message);
            if (ex is not null)
            {
                line.AppendLine().Append(ex);
            }

            line.AppendLine();
            var text = line.ToString();

            if (EchoToStderr)
            {
                Console.Error.Write(text);
            }

            var file = FilePath;
            if (file is null)
            {
                return;
            }

            lock (Sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                var info = new FileInfo(file);
                if (info.Exists && info.Length > MaxBytes)
                {
                    File.Move(file, file + ".1", overwrite: true);
                }

                File.AppendAllText(file, text, Encoding.UTF8);
            }
        }
        catch
        {
            // Günlük yazılamazsa uygulamanın çalışmasını engellememeli.
        }
    }
}
