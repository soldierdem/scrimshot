using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Scrimshot.UI.Annotations;

/// <summary>Çizim araçları.</summary>
public enum AnnotationTool
{
    Select,
    Rectangle,
    Arrow,
    Line,
    Pen,
    Highlighter,
    Text,
    Step,
    Blur,
    Pixelate,
}

/// <summary>
/// Tüm işaretleme nesnelerinin tabanı. Koordinatlar yakalama görüntüsünün fiziksel piksel
/// uzayındadır; böylece ekranda da, dışa aktarımda da aynı çözünürlükte çizilir.
/// </summary>
public abstract class Annotation
{
    protected Annotation(Color color, double thickness)
    {
        Color = color;
        Thickness = thickness;
    }

    public Color Color { get; }

    public double Thickness { get; }

    public abstract void Render(DrawingContext dc);

    protected static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }

    protected Pen CreatePen(double thickness, PenLineCap cap = PenLineCap.Round, byte alpha = 255)
    {
        var pen = new Pen(Frozen(new SolidColorBrush(Color.FromArgb(alpha, Color.R, Color.G, Color.B))), thickness)
        {
            StartLineCap = cap,
            EndLineCap = cap,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();
        return pen;
    }
}

/// <summary>Düz çizgi veya ok.</summary>
public sealed class LineAnnotation : Annotation
{
    public LineAnnotation(Color color, double thickness, Point start, bool arrow) : base(color, thickness)
    {
        Start = start;
        End = start;
        HasArrow = arrow;
    }

    public Point Start { get; }

    public Point End { get; set; }

    public bool HasArrow { get; }

    public double Length => (End - Start).Length;

    public override void Render(DrawingContext dc)
    {
        var v = End - Start;
        var len = v.Length;
        if (len < 0.5)
        {
            return;
        }

        if (!HasArrow)
        {
            dc.DrawLine(CreatePen(Thickness), Start, End);
            return;
        }

        v /= len;
        var headLength = Math.Min(Math.Max(12, Thickness * 4.2), len);
        var headWidth = headLength * 0.85;
        var normal = new Vector(-v.Y, v.X);
        var basePoint = End - v * headLength;
        var shaftEnd = End - v * (headLength * 0.7);

        dc.DrawLine(CreatePen(Thickness), Start, shaftEnd);

        var head = new StreamGeometry();
        using (var ctx = head.Open())
        {
            ctx.BeginFigure(End, isFilled: true, isClosed: true);
            ctx.LineTo(basePoint + normal * (headWidth / 2), true, true);
            ctx.LineTo(basePoint - normal * (headWidth / 2), true, true);
        }

        head.Freeze();
        var brush = Frozen(new SolidColorBrush(Color));
        var joinPen = new Pen(brush, Math.Max(1, Thickness / 3)) { LineJoin = PenLineJoin.Round };
        joinPen.Freeze();
        dc.DrawGeometry(brush, joinPen, head);
    }
}

/// <summary>Dikdörtgen çerçeve.</summary>
public sealed class RectangleAnnotation : Annotation
{
    public RectangleAnnotation(Color color, double thickness, Point start) : base(color, thickness)
    {
        Start = start;
        Rect = new Rect(start, start);
    }

    public Point Start { get; }

    public Rect Rect { get; set; }

    public override void Render(DrawingContext dc)
    {
        if (Rect.Width < 1 && Rect.Height < 1)
        {
            return;
        }

        var pen = CreatePen(Thickness, PenLineCap.Square);
        dc.DrawRectangle(null, pen, Rect);
    }
}

/// <summary>Serbest kalem veya fosforlu kalem çizgisi.</summary>
public sealed class StrokeAnnotation : Annotation
{
    private readonly List<Point> _points = new();
    private StreamGeometry? _geometry;

    public StrokeAnnotation(Color color, double thickness, Point start, bool highlighter) : base(color, thickness)
    {
        IsHighlighter = highlighter;
        _points.Add(start);
    }

    public bool IsHighlighter { get; }

    public int PointCount => _points.Count;

    public void AddPoint(Point p)
    {
        var last = _points[^1];
        if ((p - last).LengthSquared < 1.0)
        {
            return;
        }

        _points.Add(p);
        _geometry = null;
    }

    public override void Render(DrawingContext dc)
    {
        _geometry ??= BuildGeometry();
        var pen = IsHighlighter
            ? CreatePen(Thickness, PenLineCap.Square, alpha: 0x66)
            : CreatePen(Thickness);

        if (_points.Count == 1)
        {
            var brush = Frozen(new SolidColorBrush(Color.FromArgb(pen.Brush is SolidColorBrush s ? s.Color.A : (byte)255, Color.R, Color.G, Color.B)));
            dc.DrawEllipse(brush, null, _points[0], Thickness / 2, Thickness / 2);
            return;
        }

        dc.DrawGeometry(null, pen, _geometry);
    }

    /// <summary>Noktaların orta noktalarından geçen ikinci dereceden Bézier eğrileriyle yumuşatılmış çizgi.</summary>
    private StreamGeometry BuildGeometry()
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(_points[0], isFilled: false, isClosed: false);
            if (_points.Count == 2 || IsHighlighter && _points.Count < 4)
            {
                for (var i = 1; i < _points.Count; i++)
                {
                    ctx.LineTo(_points[i], true, true);
                }
            }
            else
            {
                for (var i = 1; i < _points.Count - 1; i++)
                {
                    var mid = new Point((_points[i].X + _points[i + 1].X) / 2, (_points[i].Y + _points[i + 1].Y) / 2);
                    ctx.QuadraticBezierTo(_points[i], mid, true, true);
                }

                ctx.LineTo(_points[^1], true, true);
            }
        }

        g.Freeze();
        return g;
    }
}

/// <summary>Serbest metin.</summary>
public sealed class TextAnnotation : Annotation
{
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly Typeface Typeface = new(Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public TextAnnotation(Color color, double fontSize, Point origin, string text) : base(color, fontSize)
    {
        Origin = origin;
        Text = text;
    }

    public Point Origin { get; }

    public string Text { get; }

    public double FontSize => Thickness;

    public static FormattedText Format(string text, double fontSize, Brush brush) =>
        new(text, CultureInfo.GetCultureInfo("tr-TR"), FlowDirection.LeftToRight, Typeface, fontSize, brush, 1.0);

    public override void Render(DrawingContext dc)
    {
        var ft = Format(Text, FontSize, Frozen(new SolidColorBrush(Color)));
        dc.DrawText(ft, Origin);
    }
}

/// <summary>Otomatik artan adım numarası (1, 2, 3…).</summary>
public sealed class StepAnnotation : Annotation
{
    public StepAnnotation(Color color, double radius, Point center, int number) : base(color, radius)
    {
        Center = center;
        Number = number;
    }

    public Point Center { get; }

    public int Number { get; }

    public double Radius => Thickness;

    public override void Render(DrawingContext dc)
    {
        var fill = Frozen(new SolidColorBrush(Color));
        var ring = new Pen(Frozen(new SolidColorBrush(Color.FromArgb(230, 255, 255, 255))), Math.Max(1.5, Radius * 0.12));
        ring.Freeze();
        dc.DrawEllipse(fill, ring, Center, Radius, Radius);

        // Açık renk zeminlerde koyu, koyu zeminlerde beyaz rakam.
        var luminance = (0.299 * Color.R + 0.587 * Color.G + 0.114 * Color.B) / 255.0;
        var textBrush = luminance > 0.65 ? Brushes.Black : Brushes.White;
        var text = Number.ToString(CultureInfo.InvariantCulture);
        var size = Radius * (text.Length > 1 ? 1.0 : 1.2);
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(TextAnnotation.Font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), size, textBrush, 1.0);
        dc.DrawText(ft, new Point(Center.X - ft.Width / 2, Center.Y - ft.Height / 2));
    }
}

/// <summary>Bulanıklaştırma veya pikselleştirme bölgesi (hassas bilgi gizleme).</summary>
public sealed class RegionEffectAnnotation : Annotation
{
    public RegionEffectAnnotation(Point start, bool pixelate, double strength) : base(Colors.White, strength)
    {
        Start = start;
        Region = new Rect(start, start);
        IsPixelate = pixelate;
    }

    public Point Start { get; }

    public Rect Region { get; set; }

    public bool IsPixelate { get; }

    /// <summary>İşlenmiş bölge görüntüsü; sürükleme sırasında null (yalnızca çerçeve çizilir).</summary>
    public BitmapSource? Image { get; set; }

    public override void Render(DrawingContext dc)
    {
        if (Image is not null)
        {
            dc.DrawImage(Image, Region);
            return;
        }

        var fill = Frozen(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)));
        var pen = new Pen(Frozen(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255))), 1) { DashStyle = DashStyles.Dash };
        pen.Freeze();
        dc.DrawRectangle(fill, pen, Region);
    }
}
