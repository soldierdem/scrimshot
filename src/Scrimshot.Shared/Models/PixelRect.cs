namespace Scrimshot.Models;

/// <summary>Fiziksel piksel cinsinden tamsayı dikdörtgen (sağ/alt kenar hariç). Arayüz çatısından bağımsızdır.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Left => X;

    public int Top => Y;

    public int Right => X + Width;

    public int Bottom => Y + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public double CenterX => X + Width / 2.0;

    public double CenterY => Y + Height / 2.0;

    public static PixelRect FromEdges(int left, int top, int right, int bottom) =>
        new(Math.Min(left, right), Math.Min(top, bottom), Math.Abs(right - left), Math.Abs(bottom - top));

    public bool Contains(double x, double y) => x >= X && x < Right && y >= Y && y < Bottom;

    public PixelRect Offset(int dx, int dy) => this with { X = X + dx, Y = Y + dy };

    public PixelRect Intersect(PixelRect other)
    {
        var l = Math.Max(Left, other.Left);
        var t = Math.Max(Top, other.Top);
        var r = Math.Min(Right, other.Right);
        var b = Math.Min(Bottom, other.Bottom);
        return r > l && b > t ? new PixelRect(l, t, r - l, b - t) : default;
    }

    /// <summary>İki dikdörtgeni kapsayan en küçük dikdörtgen.</summary>
    public PixelRect Union(PixelRect other)
    {
        if (IsEmpty)
        {
            return other;
        }

        if (other.IsEmpty)
        {
            return this;
        }

        return FromEdges(Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
    }

    /// <summary>Dikdörtgeni boyutunu koruyarak (gerekirse küçülterek) verilen sınırların içine taşır.</summary>
    public PixelRect ClampInside(PixelRect bounds)
    {
        var w = Math.Min(Width, bounds.Width);
        var h = Math.Min(Height, bounds.Height);
        var x = Math.Clamp(X, bounds.Left, bounds.Right - w);
        var y = Math.Clamp(Y, bounds.Top, bounds.Bottom - h);
        return new PixelRect(x, y, w, h);
    }

    /// <summary>İki dikdörtgenin ortak alanının piksel sayısı.</summary>
    public long IntersectionArea(PixelRect other)
    {
        var i = Intersect(other);
        return i.IsEmpty ? 0 : (long)i.Width * i.Height;
    }

    public override string ToString() => $"{X},{Y} {Width}x{Height}";
}
