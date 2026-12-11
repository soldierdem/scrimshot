using System.Windows;

namespace Scrimshot.Models;

/// <summary><see cref="PixelRect"/> için WPF dönüşümleri.</summary>
public static class PixelRectExtensions
{
    public static Rect ToRect(this PixelRect r) => new(r.X, r.Y, r.Width, r.Height);

    public static Point CenterPoint(this PixelRect r) => new(r.CenterX, r.CenterY);

    public static bool Contains(this PixelRect r, Point p) => r.Contains(p.X, p.Y);
}
