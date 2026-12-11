using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace Scrimshot.Linux.UI;

/// <summary>"Forge" teması: sıcak grafit nötrler, köz turuncusu vurgu, keskin köşeler (Windows sürümüyle aynı palet).</summary>
public static class Forge
{
    public static readonly Color Accent = Color.Parse("#F2701D");
    public static readonly Color AccentHover = Color.Parse("#FF8636");
    public static readonly Color Panel = Color.Parse("#F21E1C1A");
    public static readonly Color PanelBorder = Color.Parse("#4D463F");
    public static readonly Color Text = Color.Parse("#ECE6DF");
    public static readonly Color TextMuted = Color.Parse("#A39A90");

    public static readonly IBrush AccentBrush = new SolidColorBrush(Accent);
    public static readonly IBrush PanelBrush = new SolidColorBrush(Panel);
    public static readonly IBrush PanelBorderBrush = new SolidColorBrush(PanelBorder);
    public static readonly IBrush TextBrush = new SolidColorBrush(Text);
    public static readonly IBrush TextMutedBrush = new SolidColorBrush(TextMuted);
    public static readonly IBrush HardShadowBrush = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0));

    public static readonly FontFamily UiFont = new("fonts:Inter#Inter, $Default");
    public static readonly FontFamily MonoFont = new("DejaVu Sans Mono, Liberation Mono, Ubuntu Mono, Noto Sans Mono, Cascadia Mono, Consolas, monospace");
    public static readonly Typeface TextTypeface = new(UiFont, FontStyle.Normal, FontWeight.SemiBold);
    public static readonly Typeface BoldTypeface = new(UiFont, FontStyle.Normal, FontWeight.Bold);
    public static readonly Typeface MonoTypeface = new(MonoFont);

    /// <summary>İşaretleme paleti.</summary>
    public static readonly Color[] Palette =
    [
        Color.Parse("#E53935"),
        Color.Parse("#F2701D"),
        Color.Parse("#FBC02D"),
        Color.Parse("#43A047"),
        Color.Parse("#1E88E5"),
        Color.Parse("#8E24AA"),
        Color.Parse("#FFFFFF"),
        Color.Parse("#111111"),
    ];

    /// <summary>24×24 kontur ikonunu, sahibinin Foreground rengini izleyecek şekilde oluşturur.</summary>
    public static Control Icon(string data, TemplatedControl owner, double size = 18, double strokeThickness = 1.7)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data),
            StrokeThickness = strokeThickness,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
        };
        path.Bind(Shape.StrokeProperty, owner.GetObservable(TemplatedControl.ForegroundProperty));
        return Wrap(path, size);
    }

    /// <summary>Sabit renkli ikon.</summary>
    public static Control Icon(string data, IBrush brush, double size = 18, double strokeThickness = 1.7) =>
        Wrap(new Path
        {
            Data = Geometry.Parse(data),
            Stroke = brush,
            StrokeThickness = strokeThickness,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
        }, size);

    /// <summary>Panel: koyu zemin, ince kenar ve sert ofset gölge (yumuşak gölge yerine).</summary>
    public static Control OverlayPanel(Control content, Thickness padding)
    {
        var grid = new Grid();
        grid.Children.Add(new Border { Background = HardShadowBrush, Margin = new Thickness(3, 3, -3, -3), CornerRadius = new CornerRadius(3) });
        grid.Children.Add(new Border
        {
            Background = PanelBrush,
            BorderBrush = PanelBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = padding,
            Child = content,
        });
        return grid;
    }

    public static TextBlock Mono(string text, double size = 11, IBrush? brush = null) => new()
    {
        Text = text,
        FontFamily = MonoFont,
        FontSize = size,
        Foreground = brush ?? TextMutedBrush,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Control Wrap(Control path, double size)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = canvas, Stretch = Stretch.Uniform };
    }
}
