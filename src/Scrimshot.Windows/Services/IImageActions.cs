using System.Windows;
using System.Windows.Media.Imaging;
using Scrimshot.Models;

namespace Scrimshot.Services;

/// <summary>
/// Yakalama ekranı, pin pencereleri ve geçmiş galerisinin ortak kullandığı görüntü eylemleri.
/// <see cref="Core.AppController"/> tarafından uygulanır.
/// </summary>
public interface IImageActions
{
    /// <summary>Görüntüyü panoya kopyalar ve bildirim gösterir.</summary>
    bool CopyImage(BitmapSource image, bool addToHistory = true);

    /// <summary>"Farklı Kaydet" penceresiyle kaydeder. İptal veya hata durumunda false döner.</summary>
    bool SaveImage(BitmapSource image, bool addToHistory = true, Window? owner = null);

    /// <summary>Görüntüyü her zaman üstte kalan bir pencere olarak ekrana sabitler.</summary>
    /// <param name="screenRect">Pencerenin açılacağı fiziksel ekran konumu; null ise imleç konumu.</param>
    void PinImage(BitmapSource image, PixelRect? screenRect, bool addToHistory = true);

    /// <summary>OCR ile metni tanıyıp panoya kopyalar. Metin bulunduysa true döner.</summary>
    Task<bool> CopyTextFromImageAsync(BitmapSource image, CancellationToken cancellationToken = default);

    /// <summary>Görüntüyü Google Lens'e yükleyip sonucu tarayıcıda açar. Sayfa açıldıysa true döner.</summary>
    Task<bool> SearchImageOnWebAsync(BitmapSource image, CancellationToken cancellationToken = default);

    /// <summary>Görüntüdeki metni OCR ile okuyup seçili arama motorunda arar. Sayfa açıldıysa true döner.</summary>
    Task<bool> SearchTextOnWebAsync(BitmapSource image, CancellationToken cancellationToken = default);

    /// <summary>Metni panoya kopyalar ve verilen bildirimi gösterir.</summary>
    void CopyText(string text, string notification);
}
