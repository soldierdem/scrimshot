using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Scrimshot.Linux.UI;

/// <summary>Çizim araçları (Windows sürümüyle aynı takım).</summary>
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
/// İşaretleme nesnelerinin tabanı. Koordinatlar seçilen ekranın görüntüsünün fiziksel piksel uzayındadır;
/// ekranda ölçeklenerek, dışa aktarımda birebir çizilir.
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

    protected Pen CreatePen(double thickness, PenLineCap cap = PenLineCap.Round, byte alpha = 255) =>
        new(new SolidColorBrush(Color.FromArgb(alpha, Color.R, Color.G, Color.B)), thickness, lineCap: cap, lineJoin: PenLineJoin.Round);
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

    public double Length => Vector.Distance((Vector)Start, (Vector)End);

    public override void Render(DrawingContext dc)
    {
        Vector v = End - Start;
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
            ctx.BeginFigure(End, isFilled: true);
            ctx.LineTo(basePoint + normal * (headWidth / 2));
            ctx.LineTo(basePoint - normal * (headWidth / 2));
            ctx.EndFigure(isClosed: true);
        }

        var brush = new SolidColorBrush(Color);
        dc.DrawGeometry(brush, new Pen(brush, Math.Max(1, Thickness / 3), lineJoin: PenLineJoin.Round), head);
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

        dc.DrawRectangle(null, CreatePen(Thickness, PenLineCap.Square), Rect);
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
        if (((Vector)(p - last)).SquaredLength < 1.0)
        {
            return;
        }

        _points.Add(p);
        _geometry = null;
    }

    public override void Render(DrawingContext dc)
    {
        var alpha = IsHighlighter ? (byte)0x66 : (byte)255;
        if (_points.Count == 1)
        {
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, Color.R, Color.G, Color.B)), null, _points[0], Thickness / 2, Thickness / 2);
            return;
        }

        _geometry ??= BuildGeometry();
        dc.DrawGeometry(null, CreatePen(Thickness, IsHighlighter ? PenLineCap.Square : PenLineCap.Round, alpha), _geometry);
    }

    /// <summary>Noktaların orta noktalarından geçen ikinci dereceden Bézier eğrileriyle yumuşatılmış çizgi.</summary>
    private StreamGeometry BuildGeometry()
    {
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(_points[0], isFilled: false);
        if (_points.Count == 2 || IsHighlighter && _points.Count < 4)
        {
            for (var i = 1; i < _points.Count; i++)
            {
                ctx.LineTo(_points[i]);
            }
        }
        else
        {
            for (var i = 1; i < _points.Count - 1; i++)
            {
                var mid = new Point((_points[i].X + _points[i + 1].X) / 2, (_points[i].Y + _points[i + 1].Y) / 2);
                ctx.QuadraticBezierTo(_points[i], mid);
            }

            ctx.LineTo(_points[^1]);
        }

        ctx.EndFigure(isClosed: false);
        return g;
    }
}

/// <summary>Serbest metin.</summary>
public sealed class TextAnnotation : Annotation
{
    public TextAnnotation(Color color, double fontSize, Point origin, string text) : base(color, fontSize)
    {
        Origin = origin;
        Text = text;
    }

    public Point Origin { get; }

    public string Text { get; }

    public double FontSize => Thickness;

    public static FormattedText Format(string text, double fontSize, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Forge.TextTypeface, fontSize, brush);

    public override void Render(DrawingContext dc) =>
        dc.DrawText(Format(Text, FontSize, new SolidColorBrush(Color)), Origin);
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
        var ring = new Pen(new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)), Math.Max(1.5, Radius * 0.12));
        dc.DrawEllipse(new SolidColorBrush(Color), ring, Center, Radius, Radius);

        // Açık renk zeminlerde koyu, koyu zeminlerde beyaz rakam.
        var luminance = (0.299 * Color.R + 0.587 * Color.G + 0.114 * Color.B) / 255.0;
        var textBrush = luminance > 0.65 ? Brushes.Black : Brushes.White;
        var text = Number.ToString(CultureInfo.InvariantCulture);
        var size = Radius * (text.Length > 1 ? 1.0 : 1.2);
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Forge.BoldTypeface, size, textBrush);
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
    public Bitmap? Image { get; set; }

    public override void Render(DrawingContext dc)
    {
        if (Image is not null)
        {
            dc.DrawImage(Image, new Rect(0, 0, Image.PixelSize.Width, Image.PixelSize.Height), Region);
            return;
        }

        var pen = new Pen(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), 1, DashStyle.Dash);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), pen, Region);
    }
}

/// <summary>Nesne bazlı geri al / yinele yığını.</summary>
public sealed class AnnotationHistory
{
    private readonly List<Annotation> _items = new();
    private readonly Stack<Annotation> _redo = new();

    public IReadOnlyList<Annotation> Items => _items;

    public bool CanUndo => _items.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public event Action? Changed;

    public void Add(Annotation annotation)
    {
        _items.Add(annotation);
        _redo.Clear();
        Changed?.Invoke();
    }

    public bool Undo()
    {
        if (_items.Count == 0)
        {
            return false;
        }

        _redo.Push(_items[^1]);
        _items.RemoveAt(_items.Count - 1);
        Changed?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        _items.Add(_redo.Pop());
        Changed?.Invoke();
        return true;
    }

    public void Clear()
    {
        _items.Clear();
        _redo.Clear();
        Changed?.Invoke();
    }

    /// <summary>Bir sonraki adım numarası: mevcut en büyük numara + 1.</summary>
    public int NextStepNumber() => _items.OfType<StepAnnotation>().Select(s => s.Number).DefaultIfEmpty(0).Max() + 1;
}
