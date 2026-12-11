using System.Text.RegularExpressions;
using Scrimshot.Core;

namespace Scrimshot.Linux.Platform;

/// <summary>Tesseract komut satırı aracıyla metin tanıma.</summary>
public static class TesseractOcr
{
    public enum Status
    {
        Success,
        NoText,
        NotInstalled,
        LanguageMissing,
        Failed,
    }

    public sealed record Result(Status Status, string Text = "", string? Detail = null);

    private static IReadOnlyList<string>? _languages;

    public static bool IsInstalled => Shell.Which("tesseract") is not null;

    /// <summary>Kurulu dil paketleri (ör. "eng", "tur").</summary>
    public static async Task<IReadOnlyList<string>> GetLanguagesAsync()
    {
        if (_languages is { Count: > 0 })
        {
            return _languages;
        }

        if (Shell.Which("tesseract") is not { } exe)
        {
            return [];
        }

        try
        {
            var result = await Shell.RunAsync(exe, ["--list-langs"], timeout: TimeSpan.FromSeconds(10));
            var parsed = ParseLanguageList(result.StdOut + "\n" + result.StdErr);
            if (parsed.Count > 0)
            {
                _languages = parsed;
            }

            return parsed;
        }
        catch (Exception ex)
        {
            Log.Warn("Tesseract dilleri okunamadı", ex);
            return [];
        }
    }

    /// <summary><c>tesseract --list-langs</c> çıktısını ayrıştırır (başlık satırı ve "osd" atlanır).</summary>
    internal static IReadOnlyList<string> ParseLanguageList(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => Regex.IsMatch(l, "^[a-z]{3}(_[a-z_]+)?$", RegexOptions.IgnoreCase) && l != "osd")
            .Distinct()
            .ToList();

    /// <summary>Ayar değerinden ("auto", "tr", "en") Tesseract dil argümanı üretir; uygun dil yoksa null.</summary>
    internal static string? PickLanguage(string setting, IReadOnlyList<string> installed)
    {
        bool Has(string l) => installed.Contains(l);
        return setting switch
        {
            "tr" => Has("tur") ? "tur" : null,
            "en" => Has("eng") ? "eng" : null,
            _ => (Has("tur"), Has("eng")) switch
            {
                (true, true) => "tur+eng",
                (true, false) => "tur",
                (false, true) => "eng",
                _ => installed.FirstOrDefault(),
            },
        };
    }

    public static async Task<Result> RecognizeAsync(ScreenImage image, string languageSetting, CancellationToken cancellationToken = default)
    {
        if (Shell.Which("tesseract") is not { } exe)
        {
            return new Result(Status.NotInstalled);
        }

        var language = PickLanguage(languageSetting, await GetLanguagesAsync());
        if (language is null)
        {
            var package = languageSetting == "en" ? "tesseract-ocr-eng" : "tesseract-ocr-tur";
            return new Result(Status.LanguageMissing, Detail: package);
        }

        // Ekran metni küçük olduğundan Tesseract büyütülmüş görüntüde belirgin biçimde daha iyi sonuç verir.
        var input = Math.Max(image.Width, image.Height) < 1800 ? image.Resize(image.Width * 2, image.Height * 2) : image;
        var file = Path.Combine(LinuxPaths.RuntimeDirectory, $"scrimshot-ocr-{Guid.NewGuid():N}.png");
        try
        {
            await File.WriteAllBytesAsync(file, input.EncodePng(), cancellationToken);
            var result = await Shell.RunAsync(exe, [file, "stdout", "-l", language, "--psm", "3"],
                timeout: TimeSpan.FromSeconds(90), cancellationToken: cancellationToken);
            if (!result.Success)
            {
                return new Result(Status.Failed, Detail: result.StdErr.Trim());
            }

            var text = CleanUp(result.StdOut);
            return text.Length == 0 ? new Result(Status.NoText) : new Result(Status.Success, text);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warn("Tesseract çalıştırılamadı", ex);
            return new Result(Status.Failed, Detail: ex.Message);
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch
            {
                // Önemli değil.
            }
        }
    }

    /// <summary>Satır sonlarını sadeleştirir, sondaki boşlukları ve form besleme karakterini atar.</summary>
    internal static string CleanUp(string text)
    {
        var lines = text.Replace("\r", string.Empty).Replace("\f", string.Empty).Split('\n').Select(l => l.TrimEnd());
        var joined = string.Join('\n', lines).Trim();
        return Regex.Replace(joined, "\n{3,}", "\n\n");
    }
}
