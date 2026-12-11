using System.Windows;

namespace Scrimshot.Core;

/// <summary>Bir öğenin, bir çapa dikdörtgenine göre aday konumları.</summary>
public enum PlacementSlot
{
    /// <summary>Çapanın üstünde, sol kenara hizalı.</summary>
    AboveStart,

    /// <summary>Çapanın üstünde, sağ kenara hizalı.</summary>
    AboveEnd,

    /// <summary>Çapanın altında, sol kenara hizalı.</summary>
    BelowStart,

    /// <summary>Çapanın altında, sağ kenara hizalı.</summary>
    BelowEnd,

    /// <summary>Çapanın sağında, üst kenara hizalı.</summary>
    RightStart,

    /// <summary>Çapanın solunda, üst kenara hizalı.</summary>
    LeftStart,

    /// <summary>Çapanın içinde sol-üst köşede.</summary>
    InsideTopStart,

    /// <summary>Çapanın içinde sağ-alt köşede.</summary>
    InsideBottomEnd,
}

/// <summary>
/// Yüzen öğeleri (boyut etiketi, araç çubuğu) seçim alanının yanına, monitör sınırlarından
/// taşmayacak şekilde akıllıca yerleştirir.
/// </summary>
public static class PlacementHelper
{
    /// <summary>
    /// Adayları sırayla dener; sınırların içine tamamen sığan ilk adayı döndürür.
    /// Hiçbiri sığmazsa ilk adayı sınırlara kırparak döndürür.
    /// </summary>
    public static Point Place(Rect anchor, Size size, Rect bounds, double gap, params PlacementSlot[] slots)
    {
        if (slots.Length == 0)
        {
            slots = [PlacementSlot.BelowEnd];
        }

        foreach (var slot in slots)
        {
            var p = Candidate(anchor, size, gap, slot);
            var rect = new Rect(p, size);
            if (rect.Left >= bounds.Left && rect.Top >= bounds.Top &&
                rect.Right <= bounds.Right && rect.Bottom <= bounds.Bottom)
            {
                return p;
            }
        }

        var fallback = Candidate(anchor, size, gap, slots[0]);
        return Clamp(fallback, size, bounds);
    }

    public static Point Clamp(Point p, Size size, Rect bounds)
    {
        var x = Math.Max(bounds.Left, Math.Min(p.X, bounds.Right - size.Width));
        var y = Math.Max(bounds.Top, Math.Min(p.Y, bounds.Bottom - size.Height));
        return new Point(x, y);
    }

    private static Point Candidate(Rect a, Size s, double gap, PlacementSlot slot) => slot switch
    {
        PlacementSlot.AboveStart => new Point(a.Left, a.Top - gap - s.Height),
        PlacementSlot.AboveEnd => new Point(a.Right - s.Width, a.Top - gap - s.Height),
        PlacementSlot.BelowStart => new Point(a.Left, a.Bottom + gap),
        PlacementSlot.BelowEnd => new Point(a.Right - s.Width, a.Bottom + gap),
        PlacementSlot.RightStart => new Point(a.Right + gap, a.Top),
        PlacementSlot.LeftStart => new Point(a.Left - gap - s.Width, a.Top),
        PlacementSlot.InsideTopStart => new Point(a.Left + gap, a.Top + gap),
        PlacementSlot.InsideBottomEnd => new Point(a.Right - gap - s.Width, a.Bottom - gap - s.Height),
        _ => new Point(a.Left, a.Bottom + gap),
    };
}
