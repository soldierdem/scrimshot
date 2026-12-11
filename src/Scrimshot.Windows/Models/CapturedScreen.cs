using System.Windows;
using System.Windows.Media.Imaging;

namespace Scrimshot.Models;

/// <summary>
/// Tüm sanal masaüstünün (bütün monitörler) dondurulmuş görüntüsü.
/// <see cref="Image"/> ve <see cref="Monitors"/> koordinatları sanal masaüstünün sol-üst
/// köşesine göredir; yani görüntünün (0,0) pikseli = <see cref="VirtualBounds"/>'un sol-üstü.
/// </summary>
public sealed class CapturedScreen
{
    public CapturedScreen(BitmapSource image, PixelRect virtualBounds, IReadOnlyList<MonitorInfo> absoluteMonitors)
    {
        Image = image;
        VirtualBounds = virtualBounds;
        Monitors = absoluteMonitors.Select(m => m.Offset(-virtualBounds.X, -virtualBounds.Y)).ToArray();
        LocalBounds = new PixelRect(0, 0, virtualBounds.Width, virtualBounds.Height);
    }

    /// <summary>Bgr32 biçimli, dondurulmuş (frozen) tam ekran görüntüsü.</summary>
    public BitmapSource Image { get; }

    /// <summary>Sanal masaüstünün ekran koordinatlarındaki fiziksel sınırları.</summary>
    public PixelRect VirtualBounds { get; }

    /// <summary>(0,0)'dan başlayan görüntü sınırları.</summary>
    public PixelRect LocalBounds { get; }

    /// <summary>Görüntü koordinatlarına çevrilmiş monitörler.</summary>
    public IReadOnlyList<MonitorInfo> Monitors { get; }

    /// <summary>Noktayı içeren monitörü; yoksa en yakın monitörü döndürür.</summary>
    public MonitorInfo MonitorAt(Point p)
    {
        MonitorInfo? best = null;
        var bestDistance = double.MaxValue;
        foreach (var m in Monitors)
        {
            if (m.Bounds.Contains(p))
            {
                return m;
            }

            var dx = Math.Max(Math.Max(m.Bounds.Left - p.X, 0), p.X - m.Bounds.Right);
            var dy = Math.Max(Math.Max(m.Bounds.Top - p.Y, 0), p.Y - m.Bounds.Bottom);
            var d = dx * dx + dy * dy;
            if (d < bestDistance)
            {
                bestDistance = d;
                best = m;
            }
        }

        return best ?? Monitors[0];
    }

    /// <summary>Dikdörtgenle en çok kesişen monitörü döndürür.</summary>
    public MonitorInfo MonitorFor(PixelRect rect)
    {
        var best = MonitorAt(rect.CenterPoint());
        long bestArea = best.Bounds.IntersectionArea(rect);
        foreach (var m in Monitors)
        {
            var area = m.Bounds.IntersectionArea(rect);
            if (area > bestArea)
            {
                bestArea = area;
                best = m;
            }
        }

        return best;
    }
}
