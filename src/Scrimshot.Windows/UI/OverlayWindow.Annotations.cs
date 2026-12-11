using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Scrimshot.Core;
using Scrimshot.Models;
using Scrimshot.UI.Annotations;

namespace Scrimshot.UI;

/// <summary>İşaretleme araçları: çizim, metin düzenleme, renk ve kalınlık.</summary>
public partial class OverlayWindow
{
    /// <summary>Kalınlık seviyeleri (DIP; monitör ölçeğiyle çarpılır).</summary>
    private static readonly double[] StrokeLevels = [2, 4, 8];
    private static readonly double[] FontLevels = [14, 20, 30];
    private static readonly double[] StepRadiusLevels = [10, 13, 18];
    private static readonly int[] BlurLevels = [5, 9, 15];
    private static readonly int[] PixelLevels = [7, 11, 18];

    private AnnotationTool _tool = AnnotationTool.Select;
    private Color _color = Color.FromRgb(0xE5, 0x39, 0x35);
    private int _thicknessLevel = 1;
    private Annotation? _activeAnnotation;
    private TextBox? _textBox;
    private Point _textOrigin;
    private double _textFontSize;

    private double SelectionScale => _capture is not null && _selection is PixelRect s ? _capture.MonitorFor(s).Scale : _deviceScale;

    private void SetTool(AnnotationTool tool)
    {
        CommitTextEdit();
        if (_pickerActive && !_pickerExitsOverlay)
        {
            ExitPicker();
        }

        _tool = tool;
        SyncToolButtons();
        Cursor = CursorFor(HitTest(CursorInCanvas()));
    }

    private void BeginDrawing(Point p)
    {
        var scale = SelectionScale;
        var stroke = StrokeLevels[_thicknessLevel] * scale;

        switch (_tool)
        {
            case AnnotationTool.Text:
                BeginTextEdit(p);
                return;
            case AnnotationTool.Step:
                var radius = StepRadiusLevels[_thicknessLevel] * scale;
                _history.Add(new StepAnnotation(_color, radius, p, _history.NextStepNumber()));
                return;
            case AnnotationTool.Rectangle:
                _activeAnnotation = new RectangleAnnotation(_color, stroke, p);
                break;
            case AnnotationTool.Arrow:
                _activeAnnotation = new LineAnnotation(_color, stroke, p, arrow: true);
                break;
            case AnnotationTool.Line:
                _activeAnnotation = new LineAnnotation(_color, stroke, p, arrow: false);
                break;
            case AnnotationTool.Pen:
                _activeAnnotation = new StrokeAnnotation(_color, stroke, p, highlighter: false);
                break;
            case AnnotationTool.Highlighter:
                _activeAnnotation = new StrokeAnnotation(_color, stroke * 3.5, p, highlighter: true);
                break;
            case AnnotationTool.Blur:
                _activeAnnotation = new RegionEffectAnnotation(p, pixelate: false, BlurLevels[_thicknessLevel] * scale);
                break;
            case AnnotationTool.Pixelate:
                _activeAnnotation = new RegionEffectAnnotation(p, pixelate: true, PixelLevels[_thicknessLevel] * scale);
                break;
            default:
                return;
        }

        _drag = DragMode.Drawing;
        Layer.Active = _activeAnnotation;
        Layer.InvalidateVisual();
        CaptureMouse();
        UpdateSelectionVisuals();
    }

    private void UpdateDrawing(Point p, bool shift)
    {
        switch (_activeAnnotation)
        {
            case LineAnnotation line:
                line.End = shift ? SnapAngle(line.Start, p) : p;
                break;
            case RectangleAnnotation rect:
                rect.Rect = MakeRect(rect.Start, p, shift);
                break;
            case StrokeAnnotation stroke:
                stroke.AddPoint(shift ? SnapAngle(_dragStart, p) : p);
                break;
            case RegionEffectAnnotation region:
                region.Region = MakeRect(region.Start, p, shift);
                break;
        }

        Layer.InvalidateVisual();
    }

    private void EndDrawing(Point p, bool shift)
    {
        UpdateDrawing(p, shift);
        var annotation = _activeAnnotation;
        _activeAnnotation = null;
        Layer.Active = null;

        var keep = annotation switch
        {
            LineAnnotation line => line.Length >= 3,
            RectangleAnnotation rect => rect.Rect.Width >= 2 || rect.Rect.Height >= 2,
            StrokeAnnotation => true,
            RegionEffectAnnotation region => region.Region.Width >= 3 && region.Region.Height >= 3,
            _ => false,
        };

        if (keep && annotation is RegionEffectAnnotation effect && _capture is not null)
        {
            var r = effect.Region;
            var pr = new PixelRect((int)Math.Floor(r.X), (int)Math.Floor(r.Y), (int)Math.Ceiling(r.Width), (int)Math.Ceiling(r.Height))
                .Intersect(_capture.LocalBounds);
            if (pr.IsEmpty)
            {
                keep = false;
            }
            else
            {
                effect.Region = pr.ToRect();
                effect.Image = effect.IsPixelate
                    ? BitmapHelper.Pixelate(_capture.Image, pr, (int)Math.Round(effect.Thickness))
                    : BitmapHelper.Blur(_capture.Image, pr, (int)Math.Round(effect.Thickness));
            }
        }

        if (keep && annotation is not null)
        {
            _history.Add(annotation);
        }
        else
        {
            Layer.InvalidateVisual();
        }
    }

    private static Rect MakeRect(Point a, Point b, bool square)
    {
        if (square)
        {
            var size = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
            b = new Point(a.X + Math.Sign(b.X - a.X) * size, a.Y + Math.Sign(b.Y - a.Y) * size);
        }

        return new Rect(a, b);
    }

    /// <summary>Shift basılıyken açıyı 45°'nin katlarına yapıştırır.</summary>
    private static Point SnapAngle(Point origin, Point p)
    {
        var v = p - origin;
        var len = v.Length;
        if (len < 0.001)
        {
            return p;
        }

        var angle = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * (Math.PI / 4);
        return new Point(origin.X + Math.Cos(angle) * len, origin.Y + Math.Sin(angle) * len);
    }

    // ------------------------------------------------------------------ Metin aracı

    private void BeginTextEdit(Point p)
    {
        _textFontSize = FontLevels[_thicknessLevel] * SelectionScale;
        _textOrigin = p;
        var border = Math.Max(1, Math.Round(SelectionScale));
        _textBox = new TextBox
        {
            Style = null,
            OverridesDefaultStyle = false,
            FontFamily = TextAnnotation.Font,
            FontWeight = FontWeights.SemiBold,
            FontSize = _textFontSize,
            Foreground = new SolidColorBrush(_color),
            CaretBrush = new SolidColorBrush(_color),
            Background = new SolidColorBrush(Color.FromArgb(0x20, 0, 0, 0)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(border),
            Padding = new Thickness(0),
            AcceptsReturn = true,
            AcceptsTab = false,
            MinWidth = _textFontSize * 2,
            MinHeight = 0,
            TextWrapping = TextWrapping.NoWrap,
            Cursor = Cursors.IBeam,
        };
        _textBox.Template = CreatePlainTextBoxTemplate();
        _textBox.PreviewKeyDown += OnTextBoxPreviewKeyDown;
        Canvas.SetLeft(_textBox, p.X);
        Canvas.SetTop(_textBox, p.Y - _textFontSize * 0.7);
        PixelCanvas.Children.Add(_textBox);
        _textBox.Loaded += (_, _) => Keyboard.Focus(_textBox);
    }

    private static ControlTemplate CreatePlainTextBoxTemplate()
    {
        var template = new ControlTemplate(typeof(TextBox));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Control.Background))
        {
            RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
        });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding(nameof(Control.BorderBrush))
        {
            RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
        });
        border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding(nameof(Control.BorderThickness))
        {
            RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
        });
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(FocusableProperty, false);
        border.AppendChild(host);
        template.VisualTree = border;
        return template;
    }

    private void OnTextBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelTextEdit();
            Keyboard.Focus(this);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            CommitTextEdit();
            Keyboard.Focus(this);
            e.Handled = true;
        }
    }

    private void CommitTextEdit()
    {
        if (_textBox is null)
        {
            return;
        }

        var text = _textBox.Text.TrimEnd();
        var left = Canvas.GetLeft(_textBox);
        var top = Canvas.GetTop(_textBox);
        var border = _textBox.BorderThickness.Left;
        RemoveTextBox();

        if (!string.IsNullOrWhiteSpace(text))
        {
            // TextBox içindeki metin görünümü yatayda 2 px iç boşluk kullanır; konumu birebir koru.
            var origin = new Point(left + border + 2, top + border);
            _history.Add(new TextAnnotation(_color, _textFontSize, origin, text));
        }
    }

    private void CancelTextEdit() => RemoveTextBox();

    private void RemoveTextBox()
    {
        if (_textBox is null)
        {
            return;
        }

        _textBox.PreviewKeyDown -= OnTextBoxPreviewKeyDown;
        PixelCanvas.Children.Remove(_textBox);
        _textBox = null;
    }

    // ------------------------------------------------------------------ Renk ve kalınlık

    private void SetColor(Color color)
    {
        _color = color;
        if (_textBox is not null)
        {
            _textBox.Foreground = new SolidColorBrush(color);
            _textBox.CaretBrush = new SolidColorBrush(color);
        }

        SyncColorButton();
    }

    private void SetThickness(int level)
    {
        _thicknessLevel = Math.Clamp(level, 0, StrokeLevels.Length - 1);
        SyncThicknessButtons();
    }
}
