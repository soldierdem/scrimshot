using System.Windows.Media.Imaging;
using Scrimshot.Core;

namespace Scrimshot.Services;

/// <summary>WPF görüntüleri için web araması köprüsü; asıl mantık ortak <see cref="WebSearch"/> sınıfındadır.</summary>
public static class WebSearchService
{
    public const int MaxUploadDimension = WebSearch.MaxUploadDimension;

    public const int MaxQueryLength = WebSearch.MaxQueryLength;

    /// <summary>Görüntüyü (gerekirse küçültüp) Google Lens'e yükler ve sonuç sayfasının adresini döndürür.</summary>
    public static Task<Uri> UploadToLensAsync(BitmapSource image, CancellationToken cancellationToken = default) =>
        WebSearch.UploadToLensAsync(PrepareUpload(image), cancellationToken);

    public static Uri? BuildTextSearchUri(string engine, string text) => WebSearch.BuildTextSearchUri(engine, text);

    public static string NormalizeQuery(string? text) => WebSearch.NormalizeQuery(text);

    public static bool OpenInBrowser(Uri uri) => WebSearch.OpenInBrowser(uri);

    internal static byte[] PrepareUpload(BitmapSource image)
    {
        var longest = Math.Max(image.PixelWidth, image.PixelHeight);
        var source = longest > MaxUploadDimension
            ? BitmapHelper.CreateThumbnail(image, MaxUploadDimension, MaxUploadDimension)
            : image;
        return BitmapHelper.EncodePng(source);
    }
}
