using System.Windows.Media;
using System.Windows.Media.Imaging;
using Scrimshot.Core;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Scrimshot.Services;

/// <summary>OCR sonucu.</summary>
/// <param name="Text">Tanınan metin (satırlar korunur).</param>
/// <param name="Error">Hata/uyarı mesajı (başarısızlık durumunda).</param>
/// <param name="Notice">Başarılı ama bilgilendirilmesi gereken durum (ör. istenen dil yok, diğeri kullanıldı).</param>
public sealed record OcrOutcome(bool Success, string Text, string? Error, string? Notice, string? LanguageTag);

/// <summary>Windows.Media.Ocr ile tamamen çevrimdışı metin tanıma (Türkçe / İngilizce).</summary>
public static class OcrService
{
    public const string LanguageHelp =
        "Ayarlar › Zaman ve dil › Dil ve bölge › Dil ekle bölümünden Türkçe veya İngilizce'yi " +
        "\"Optik karakter tanıma\" özelliğiyle birlikte yükleyin.";

    public static IReadOnlyList<string> AvailableLanguageTags =>
        OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToArray();

    public static async Task<OcrOutcome> RecognizeAsync(BitmapSource image, string preference, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!image.IsFrozen)
            {
                image.Freeze();
            }

            var (engine, notice) = CreateEngine(preference);
            if (engine is null)
            {
                return new OcrOutcome(false, string.Empty, "Türkçe veya İngilizce OCR dil paketi yüklü değil. " + LanguageHelp, null, null);
            }

            // Büyük görüntülerde ölçekleme ve piksel kopyalamasını UI iş parçacığı dışında yap.
            using var bitmap = await Task.Run(() => ToSoftwareBitmap(PrepareImage(image)), cancellationToken).ConfigureAwait(false);
            var result = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken).ConfigureAwait(false);
            var text = string.Join(Environment.NewLine, result.Lines.Select(l => l.Text)).Trim();
            return new OcrOutcome(text.Length > 0, text, text.Length > 0 ? null : "Seçili alanda metin bulunamadı.", notice,
                engine.RecognizerLanguage.LanguageTag);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Error("OCR başarısız", ex);
            return new OcrOutcome(false, string.Empty, "Metin tanıma başarısız oldu: " + ex.Message, null, null);
        }
    }

    private static (OcrEngine? Engine, string? Notice) CreateEngine(string preference)
    {
        var available = OcrEngine.AvailableRecognizerLanguages.ToList();
        Language? Find(string prefix) => available.FirstOrDefault(l =>
            l.LanguageTag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

        var tr = Find("tr");
        var en = Find("en");
        string? notice = null;
        Language? chosen;

        switch (preference)
        {
            case "tr":
                chosen = tr ?? en;
                if (tr is null && en is not null)
                {
                    notice = "Türkçe OCR paketi yüklü değil; İngilizce kullanıldı.";
                }

                break;
            case "en":
                chosen = en ?? tr;
                if (en is null && tr is not null)
                {
                    notice = "İngilizce OCR paketi yüklü değil; Türkçe kullanıldı.";
                }

                break;
            default:
                chosen = tr ?? en;
                break;
        }

        if (chosen is not null)
        {
            return (OcrEngine.TryCreateFromLanguage(chosen), notice);
        }

        return (null, null);
    }

    /// <summary>Küçük metinler için 2× büyütür, motor sınırını aşan görüntüleri küçültür.</summary>
    private static BitmapSource PrepareImage(BitmapSource image)
    {
        double max = OcrEngine.MaxImageDimension;
        int w = image.PixelWidth, h = image.PixelHeight;
        var scale = 1.0;
        if (Math.Max(w, h) > max)
        {
            scale = max / Math.Max(w, h);
        }
        else if ((long)w * h < 1_500_000 && Math.Max(w, h) * 2 <= max)
        {
            scale = 2.0;
        }

        if (Math.Abs(scale - 1.0) < 0.001)
        {
            return image;
        }

        var tb = new TransformedBitmap(image, new ScaleTransform(scale, scale));
        tb.Freeze();
        return tb;
    }

    private static SoftwareBitmap ToSoftwareBitmap(BitmapSource image)
    {
        var bgra = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
        var pixels = new byte[stride * h];
        bgra.CopyPixels(pixels, stride, 0);

        using var writer = new DataWriter();
        writer.WriteBytes(pixels);
        var buffer = writer.DetachBuffer();
        return SoftwareBitmap.CreateCopyFromBuffer(buffer, BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Ignore);
    }
}
