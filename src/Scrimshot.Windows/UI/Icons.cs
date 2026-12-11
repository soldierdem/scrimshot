using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Scrimshot.UI;

/// <summary>
/// 24×24 tuvalde çizilmiş vektör ikonlar. Yazı tipine (Segoe Fluent Icons vb.) bağımlı değildir;
/// her DPI'da keskin görünür ve rengini barındıran kontrolün Foreground değerinden alır.
/// </summary>
public static class Icons
{
    public const string Select = IconPaths.Select;
    public const string Arrow = IconPaths.Arrow;
    public const string Rectangle = IconPaths.Rectangle;
    public const string Line = IconPaths.Line;
    public const string Pen = IconPaths.Pen;
    public const string Highlighter = IconPaths.Highlighter;
    public const string Text = IconPaths.Text;
    public const string Blur = IconPaths.Blur;
    public const string Pixelate = IconPaths.Pixelate;
    public const string Step = IconPaths.Step;
    public const string Undo = IconPaths.Undo;
    public const string Redo = IconPaths.Redo;
    public const string Copy = IconPaths.Copy;
    public const string Save = IconPaths.Save;
    public const string Pin = IconPaths.Pin;
    public const string Ocr = IconPaths.Ocr;
    public const string Picker = IconPaths.Picker;
    public const string Close = IconPaths.Close;
    public const string Camera = IconPaths.Camera;
    public const string History = IconPaths.History;
    public const string Settings = IconPaths.Settings;
    public const string Exit = IconPaths.Exit;
    public const string Folder = IconPaths.Folder;
    public const string Delete = IconPaths.Delete;
    public const string ZoomReset = IconPaths.ZoomReset;
    public const string Opacity = IconPaths.Opacity;
    public const string Check = IconPaths.Check;
    public const string Info = IconPaths.Info;
    public const string Warning = IconPaths.Warning;
    public const string Search = IconPaths.Search;
    public const string ImageSearch = IconPaths.ImageSearch;
    public const string TextSearch = IconPaths.TextSearch;

    /// <summary>Kontur (stroke) tabanlı ikon oluşturur.</summary>
    public static FrameworkElement Create(string data, double size = 18, double strokeThickness = 1.7, bool filled = false)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data),
            StrokeThickness = strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            SnapsToDevicePixels = false,
        };

        var foreground = new Binding(nameof(Control.Foreground))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1),
        };
        path.SetBinding(Shape.StrokeProperty, foreground);
        if (filled)
        {
            path.SetBinding(Shape.FillProperty, new Binding(nameof(Control.Foreground))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1),
            });
        }

        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = canvas, Stretch = Stretch.Uniform };
    }

    /// <summary>Sabit renkli ikon (bir Control içinde olmayan yerler için).</summary>
    public static FrameworkElement Create(string data, Brush brush, double size = 18, double strokeThickness = 1.7)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data),
            Stroke = brush,
            StrokeThickness = strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = canvas, Stretch = Stretch.Uniform };
    }
}
