namespace Scrimshot.Models;

/// <summary>Bir monitörün fiziksel piksel cinsinden sınırları ve DPI ölçeği.</summary>
/// <param name="Bounds">Monitörün tam alanı (fiziksel piksel).</param>
/// <param name="WorkArea">Görev çubuğu hariç çalışma alanı (fiziksel piksel).</param>
/// <param name="Scale">DPI ölçeği (1.0 = %100, 1.5 = %150).</param>
public sealed record MonitorInfo(string DeviceName, PixelRect Bounds, PixelRect WorkArea, double Scale, bool IsPrimary)
{
    /// <summary>Koordinatları verilen miktar kadar kaydırılmış bir kopya döndürür.</summary>
    public MonitorInfo Offset(int dx, int dy) =>
        this with { Bounds = Bounds.Offset(dx, dy), WorkArea = WorkArea.Offset(dx, dy) };
}
