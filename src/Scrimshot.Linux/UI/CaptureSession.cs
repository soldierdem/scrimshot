using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Scrimshot.Linux.Platform;
using AppSettings = Scrimshot.Models.AppSettings;

namespace Scrimshot.Linux.UI;

/// <summary>Bir monitör: masaüstü koordinatlarında fiziksel piksel sınırları ve ölçek katsayısı.</summary>
public readonly record struct ScreenInfo(PixelRect Bounds, double Scaling);

/// <summary>Yakalama ekranının uygulamadan istediği eylemler.</summary>
public interface IOverlayHost
{
    AppSettings Settings { get; }

    Task<bool> CopyImageAsync(Bitmap image, TopLevel topLevel);

    /// <summary>Kaydet penceresini gösterir; kaydedildiyse true, iptal edildiyse false.</summary>
    Task<bool> SaveImageAsync(Bitmap image, Window owner);

    void Pin(Bitmap image, PixelPoint position);

    Task<bool> RecognizeTextAsync(ScreenImage image, TopLevel topLevel);

    Task<bool> SearchImageAsync(ScreenImage image);

    Task<bool> SearchTextAsync(ScreenImage image);

    Task CopyColorAsync(string text, TopLevel topLevel);

    void SessionClosed(CaptureSession session);
}

/// <summary>
/// Tek bir yakalama: dondurulmuş masaüstü görüntüsü ve her monitör için bir yakalama penceresi.
/// Seçim tek monitörle sınırlıdır; bir pencerede seçim başlayınca diğerlerininki temizlenir.
/// </summary>
public sealed class CaptureSession
{
    private readonly List<OverlayWindow> _windows = new();

    public CaptureSession(ScreenImage image, IReadOnlyList<ScreenInfo> screens, IOverlayHost host)
    {
        Image = image;
        Host = host;
        Bitmap = image.ToBitmap();
        foreach (var (screen, region) in MapScreens(screens, image.Width, image.Height))
        {
            _windows.Add(new OverlayWindow(this, screen, region));
        }
    }

    public ScreenImage Image { get; }

    public Bitmap Bitmap { get; }

    public IOverlayHost Host { get; }

    public IReadOnlyList<OverlayWindow> Windows => _windows;

    /// <summary>Seçimi olan (araç çubuğu açık) pencere.</summary>
    public OverlayWindow? ActiveWindow { get; private set; }

    public bool IsClosed { get; private set; }

    public void Show()
    {
        foreach (var w in _windows)
        {
            w.Show();
        }

        (ActiveWindow ?? _windows.FirstOrDefault())?.Activate();
    }

    public void Hide()
    {
        foreach (var w in _windows)
        {
            w.Hide();
        }
    }

    public void Close()
    {
        if (IsClosed)
        {
            return;
        }

        IsClosed = true;
        foreach (var w in _windows)
        {
            w.Close();
        }

        Bitmap.Dispose();
        Host.SessionClosed(this);
    }

    internal void OnSelectionStarted(OverlayWindow source)
    {
        ActiveWindow = source;
        foreach (var w in _windows)
        {
            if (w != source)
            {
                w.ClearSelection();
            }
        }
    }

    /// <summary>
    /// Monitörleri yakalanan görüntünün bölgelerine eşler. Görüntü, monitörlerin birleşim alanını kaplar;
    /// boyutlar farklıysa (ör. Wayland portalı mantıksal piksel döndürdüyse) orantılı ölçeklenir.
    /// </summary>
    public static IReadOnlyList<(ScreenInfo Screen, PixelRect Region)> MapScreens(IReadOnlyList<ScreenInfo> screens, int imageWidth, int imageHeight)
    {
        var full = new PixelRect(0, 0, imageWidth, imageHeight);
        var valid = screens.Where(s => s.Bounds.Width > 0 && s.Bounds.Height > 0).ToList();
        if (valid.Count == 0)
        {
            return [(new ScreenInfo(full, 1.0), full)];
        }

        var union = valid.Select(s => s.Bounds).Aggregate((a, b) => a.Union(b));
        var sx = (double)imageWidth / union.Width;
        var sy = (double)imageHeight / union.Height;
        var result = new List<(ScreenInfo, PixelRect)>();
        foreach (var s in valid)
        {
            var x = (int)Math.Round((s.Bounds.X - union.X) * sx);
            var y = (int)Math.Round((s.Bounds.Y - union.Y) * sy);
            var r = (int)Math.Round((s.Bounds.Right - union.X) * sx);
            var b = (int)Math.Round((s.Bounds.Bottom - union.Y) * sy);
            var region = new PixelRect(x, y, r - x, b - y).Intersect(full);
            if (region.Width > 0 && region.Height > 0)
            {
                result.Add((s, region));
            }
        }

        return result.Count > 0 ? result : [(new ScreenInfo(full, 1.0), full)];
    }
}
