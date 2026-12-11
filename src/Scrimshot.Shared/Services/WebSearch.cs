using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Scrimshot.Core;

namespace Scrimshot.Services;

/// <summary>Metin araması için kullanılabilen arama motorları.</summary>
public static class SearchEngines
{
    public const string Google = "google";
    public const string Bing = "bing";
    public const string DuckDuckGo = "duckduckgo";
    public const string Yandex = "yandex";

    public static readonly IReadOnlyList<(string Id, string Name)> All =
    [
        (Google, "Google"),
        (Bing, "Bing"),
        (DuckDuckGo, "DuckDuckGo"),
        (Yandex, "Yandex"),
    ];

    public static string Normalize(string? id) =>
        All.Any(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase)) ? id!.ToLowerInvariant() : Google;

    public static string DisplayName(string id) =>
        All.FirstOrDefault(e => e.Id == Normalize(id)).Name;
}

/// <summary>
/// Görsel arama (Google Lens'e doğrudan yükleme) ve metin araması (seçili motorda sorgu).
/// Görsel yalnızca kullanıcı arama eylemini başlattığında, yalnızca Google'a gönderilir.
/// </summary>
public static class WebSearch
{
    /// <summary>Lens'e gönderilecek görüntünün en uzun kenarı (piksel). Büyükler arayüz katmanında küçültülür.</summary>
    public const int MaxUploadDimension = 2000;

    /// <summary>Metin sorgusunun en fazla uzunluğu (karakter).</summary>
    public const int MaxQueryLength = 400;

    private const string LensUploadUrl = "https://lens.google.com/v3/upload";

    // Lens, tarayıcı olmayan istemcilere farklı yanıt verebildiği için sıradan bir masaüstü tarayıcısı kimliği kullanılır.
    private const string BrowserUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private static readonly Lazy<HttpClient> Client = new(() =>
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,
            UseCookies = false,
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(45) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(BrowserUserAgent);
        var culture = CultureInfo.CurrentUICulture.Name;
        if (!string.IsNullOrEmpty(culture))
        {
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(culture);
        }

        return client;
    });

    /// <summary>
    /// PNG verisini Google Lens'e yükler ve sonuç sayfasının adresini döndürür.
    /// Ağ hatası veya beklenmeyen yanıtta <see cref="WebSearchException"/> fırlatır.
    /// </summary>
    public static async Task<Uri> UploadToLensAsync(byte[] png, CancellationToken cancellationToken = default)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "encoded_image", "scrimshot.png");

        var stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (string.IsNullOrEmpty(language) || language == "iv")
        {
            language = "en";
        }

        var url = $"{LensUploadUrl}?ep=ccm&s=&st={stamp}&hl={Uri.EscapeDataString(language)}";

        HttpResponseMessage response;
        try
        {
            response = await Client.Value.PostAsync(url, content, cancellationToken).ConfigureAwait(false);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new WebSearchException("Google Lens zamanında yanıt vermedi. İnternet bağlantınızı kontrol edin.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new WebSearchException("Google Lens'e bağlanılamadı. İnternet bağlantınızı kontrol edin.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new WebSearchException($"Google Lens isteği reddetti (HTTP {(int)response.StatusCode}).");
            }

            var final = response.RequestMessage?.RequestUri;
            if (final is null || !IsGoogleHost(final.Host) || final.AbsolutePath.StartsWith("/v3/upload", StringComparison.Ordinal))
            {
                throw new WebSearchException("Google Lens beklenmeyen bir yanıt döndürdü. Biraz sonra tekrar deneyin.");
            }

            if (IsConsentOrChallengeUri(final))
            {
                throw new WebSearchException("Google Lens doğrulama/çerez onayı istedi. Biraz sonra tekrar deneyin.");
            }

            return final;
        }
    }

    /// <summary>Metni seçili arama motorunda arayan adresi oluşturur. Boş metin için null döner.</summary>
    public static Uri? BuildTextSearchUri(string engine, string text)
    {
        var query = NormalizeQuery(text);
        if (query.Length == 0)
        {
            return null;
        }

        var q = Uri.EscapeDataString(query);
        var url = SearchEngines.Normalize(engine) switch
        {
            SearchEngines.Bing => $"https://www.bing.com/search?q={q}",
            SearchEngines.DuckDuckGo => $"https://duckduckgo.com/?q={q}",
            SearchEngines.Yandex => $"https://yandex.com.tr/search/?text={q}",
            _ => $"https://www.google.com/search?q={q}",
        };
        return new Uri(url);
    }

    /// <summary>OCR çıktısını tek satırlık arama sorgusuna dönüştürür (boşlukları sadeleştirir, kırpar).</summary>
    public static string NormalizeQuery(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var collapsed = Regex.Replace(text, @"\s+", " ").Trim();
        if (collapsed.Length <= MaxQueryLength)
        {
            return collapsed;
        }

        // Kelimenin ortasından kesme.
        var cut = collapsed.LastIndexOf(' ', MaxQueryLength);
        return collapsed[..(cut > MaxQueryLength / 2 ? cut : MaxQueryLength)];
    }

    /// <summary>Adresi varsayılan tarayıcıda açar (Windows: kabuk, Linux: xdg-open).</summary>
    public static bool OpenInBrowser(Uri uri)
    {
        try
        {
            if (OperatingSystem.IsLinux())
            {
                using var p = Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { uri.AbsoluteUri }, UseShellExecute = false });
                return p is not null;
            }

            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Tarayıcı açılamadı: {uri.Host}", ex);
            return false;
        }
    }

    internal static bool IsGoogleHost(string host) =>
        host.Equals("google.com", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".google.com", StringComparison.OrdinalIgnoreCase) ||
        host.StartsWith("www.google.", StringComparison.OrdinalIgnoreCase) ||
        host.StartsWith("lens.google.", StringComparison.OrdinalIgnoreCase);

    internal static bool IsConsentOrChallengeUri(Uri uri) =>
        uri.Host.StartsWith("consent.google.", StringComparison.OrdinalIgnoreCase) ||
        uri.AbsolutePath.StartsWith("/sorry", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Web araması kullanıcıya gösterilebilir bir nedenle başarısız oldu.</summary>
public sealed class WebSearchException : Exception
{
    public WebSearchException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}
