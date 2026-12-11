using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Scrimshot.Core;
using Scrimshot.Linux.Platform;
using Scrimshot.Services;

namespace Scrimshot.Linux.UI;

/// <summary>Araç çubuğu, renk paleti, ipucu, boyut etiketi, durum göstergesi, renk seçici ve eylemler.</summary>
public sealed partial class OverlayWindow
{
    private readonly Dictionary<AnnotationTool, ToggleButton> _toolButtons = new();
    private Control _toolbar = null!;
    private Control _palette = null!;
    private Control _hint = null!;
    private StackPanel _hintContent = null!;
    private Control _sizeLabel = null!;
    private TextBlock _sizeText = null!;
    private Control _status = null!;
    private TextBlock _statusText = null!;
    private Control _loupePanel = null!;
    private Loupe _loupe = null!;
    private TextBlock _loupeText = null!;
    private Button _undoButton = null!;
    private Button _redoButton = null!;
    private ToggleButton _pickerButton = null!;
    private Border _colorChip = null!;
    private Button _colorButton = null!;
    private readonly List<Border> _levelMarks = new();

    private bool IsPaletteOpen => _palette.IsVisible;

    private void BuildChrome()
    {
        // Araç çubuğu
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 1 };
        AddTool(bar, AnnotationTool.Select, IconPaths.Select, "Seç / taşı", "V");
        AddTool(bar, AnnotationTool.Rectangle, IconPaths.Rectangle, "Dikdörtgen", "R");
        AddTool(bar, AnnotationTool.Arrow, IconPaths.Arrow, "Ok", "A");
        AddTool(bar, AnnotationTool.Line, IconPaths.Line, "Çizgi", "L");
        AddTool(bar, AnnotationTool.Pen, IconPaths.Pen, "Kalem", "P");
        AddTool(bar, AnnotationTool.Highlighter, IconPaths.Highlighter, "Fosforlu kalem", "H");
        AddTool(bar, AnnotationTool.Text, IconPaths.Text, "Metin", "T");
        AddTool(bar, AnnotationTool.Step, IconPaths.Step, "Adım numarası", "N");
        AddTool(bar, AnnotationTool.Blur, IconPaths.Blur, "Bulanıklaştır", "B");
        AddTool(bar, AnnotationTool.Pixelate, IconPaths.Pixelate, "Pikselleştir", "X");
        bar.Children.Add(Separator());

        _colorChip = new Border { Width = 14, Height = 14, BorderBrush = Brushes.White, BorderThickness = new Thickness(1) };
        var colorButton = _colorButton = new Button { Classes = { "tool" }, Content = _colorChip };
        ToolTip.SetTip(colorButton, Tip("Renk ve kalınlık", null));
        colorButton.Click += (_, _) => TogglePalette();
        bar.Children.Add(colorButton);
        bar.Children.Add(Separator());

        _undoButton = AddAction(bar, IconPaths.Undo, "Geri al", "Ctrl+Z", () => _history.Undo());
        _redoButton = AddAction(bar, IconPaths.Redo, "Yinele", "Ctrl+Y", () => _history.Redo());
        bar.Children.Add(Separator());

        _pickerButton = new ToggleButton { Classes = { "tool" } };
        _pickerButton.Content = Forge.Icon(IconPaths.Picker, _pickerButton);
        ToolTip.SetTip(_pickerButton, Tip("Renk seçici", "I"));
        _pickerButton.Click += (_, _) => SetPicking(_pickerButton.IsChecked == true);
        bar.Children.Add(_pickerButton);
        AddAction(bar, IconPaths.Ocr, "Metni kopyala (OCR)", "Ctrl+T", RecognizeText);
        AddAction(bar, IconPaths.ImageSearch, "Görseli ara · Google Lens", "Ctrl+G", SearchImage);
        var textSearch = AddAction(bar, IconPaths.TextSearch, TextSearchTitle(), "Ctrl+Shift+G", SearchText);
        textSearch.PointerEntered += (_, _) => ToolTip.SetTip(textSearch, Tip(TextSearchTitle(), "Ctrl+Shift+G"));
        bar.Children.Add(Separator());
        AddAction(bar, IconPaths.Pin, "Ekrana sabitle", "Ctrl+P", PinSelection);
        AddAction(bar, IconPaths.Save, "Kaydet", "Ctrl+S", SaveSelection);
        bar.Children.Add(Separator());
        AddAction(bar, IconPaths.Close, "Kapat", "Esc", () => _session.Close());

        var copy = new Button { Classes = { "primary" }, Margin = new Thickness(4, 0, 0, 0) };
        var copyContent = new StackPanel { Orientation = Orientation.Horizontal };
        copyContent.Children.Add(Forge.Icon(IconPaths.Copy, copy, 16));
        copyContent.Children.Add(new TextBlock { Text = "Kopyala", Margin = new Thickness(6, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
        copy.Content = copyContent;
        ToolTip.SetTip(copy, Tip("Panoya kopyala ve kapat", "Ctrl+C · Enter"));
        copy.Click += (_, _) => CopyAndClose();
        bar.Children.Add(copy);
        _toolbar = AddChrome(Forge.OverlayPanel(bar, new Thickness(4)));

        // Renk paleti ve kalınlık
        var palette = new StackPanel { Spacing = 8 };
        var colors = new WrapPanel { Width = 8 * 26 };
        foreach (var c in Forge.Palette)
        {
            var swatch = new Button
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(c),
                BorderBrush = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            var color = c;
            swatch.Click += (_, _) =>
            {
                _color = color;
                _colorChip.Background = new SolidColorBrush(color);
                HidePalette();
            };
            colors.Children.Add(swatch);
        }

        palette.Children.Add(colors);
        var levels = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(2, 0) };
        for (var i = 0; i < StrokeLevels.Length; i++)
        {
            var level = i;
            var mark = new Border { Height = 2, Margin = new Thickness(0, 6, 0, 0), Background = Forge.AccentBrush, VerticalAlignment = VerticalAlignment.Bottom };
            _levelMarks.Add(mark);
            var content = new Grid { Width = 40, Height = 22 };
            content.Children.Add(new Border { Height = 2 + level * 2.5, Background = Forge.TextBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) });
            content.Children.Add(mark);
            var button = new Button { Classes = { "tool" }, Width = 44, Height = 28, Content = content };
            ToolTip.SetTip(button, Tip(level switch { 0 => "İnce", 1 => "Orta", _ => "Kalın" }, null));
            button.Click += (_, _) =>
            {
                _level = level;
                UpdateLevelMarks();
                HidePalette();
            };
            levels.Children.Add(button);
        }

        palette.Children.Add(levels);
        _palette = AddChrome(Forge.OverlayPanel(palette, new Thickness(8)));

        // İpucu, boyut etiketi, durum
        _hintContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        _hint = AddChrome(Forge.OverlayPanel(_hintContent, new Thickness(12, 8)));

        _sizeText = Forge.Mono(string.Empty, 12, Forge.TextBrush);
        var sizePanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        sizePanel.Children.Add(new Border { Width = 3, Height = 14, Background = Forge.AccentBrush });
        sizePanel.Children.Add(_sizeText);
        _sizeLabel = AddChrome(Forge.OverlayPanel(sizePanel, new Thickness(6, 4, 8, 4)));
        _sizeLabel.IsHitTestVisible = false;

        _statusText = new TextBlock { Foreground = Forge.TextBrush, VerticalAlignment = VerticalAlignment.Center };
        var statusPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        statusPanel.Children.Add(new Spinner { Width = 16, Height = 16 });
        statusPanel.Children.Add(_statusText);
        _status = AddChrome(Forge.OverlayPanel(statusPanel, new Thickness(12, 9)));

        // Renk seçici büyüteci
        _loupe = new Loupe(_session.Image) { Width = 110, Height = 110 };
        _loupeText = Forge.Mono(string.Empty, 12, Forge.TextBrush);
        _loupeText.HorizontalAlignment = HorizontalAlignment.Center;
        var loupeStack = new StackPanel { Spacing = 6 };
        loupeStack.Children.Add(_loupe);
        loupeStack.Children.Add(_loupeText);
        _loupePanel = AddChrome(Forge.OverlayPanel(loupeStack, new Thickness(6)));
        _loupePanel.IsHitTestVisible = false;

        _colorChip.Background = new SolidColorBrush(_color);
        SetTool(AnnotationTool.Select);
        UpdateLevelMarks();
        UpdateUndoButtons();
        ShowHint();
    }

    private Control AddChrome(Control control)
    {
        control.IsVisible = false;
        _ui.Children.Add(control);
        return control;
    }

    private void AddTool(Panel bar, AnnotationTool tool, string icon, string title, string key)
    {
        var button = new ToggleButton { Classes = { "tool" } };
        button.Content = Forge.Icon(icon, button);
        ToolTip.SetTip(button, Tip(title, key));
        button.Click += (_, _) => SetTool(_tool == tool && tool != AnnotationTool.Select ? AnnotationTool.Select : tool);
        _toolButtons[tool] = button;
        bar.Children.Add(button);
    }

    private Button AddAction(Panel bar, string icon, string title, string shortcut, Action action)
    {
        var button = new Button { Classes = { "tool" } };
        button.Content = Forge.Icon(icon, button);
        ToolTip.SetTip(button, Tip(title, shortcut));
        button.Click += (_, _) => action();
        bar.Children.Add(button);
        return button;
    }

    private static Control Separator() => new Border
    {
        Width = 1,
        Height = 18,
        Margin = new Thickness(4, 0),
        Background = Forge.PanelBorderBrush,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Control Tip(string text, string? shortcut)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = text });
        if (!string.IsNullOrEmpty(shortcut))
        {
            panel.Children.Add(Forge.Mono(shortcut, 11, Forge.AccentBrush));
        }

        return panel;
    }

    private string TextSearchTitle() => $"Metni ara · {SearchEngines.DisplayName(_session.Host.Settings.SearchEngine)}";

    private void SetTool(AnnotationTool tool)
    {
        CommitText();
        _tool = tool;
        foreach (var (t, b) in _toolButtons)
        {
            b.IsChecked = t == tool;
        }

        if (_picking)
        {
            SetPicking(false);
        }

        _surface.Cursor = tool == AnnotationTool.Text ? new Cursor(StandardCursorType.Ibeam) : CrossCursor;
        _surface.InvalidateVisual();
    }

    private void UpdateLevelMarks()
    {
        for (var i = 0; i < _levelMarks.Count; i++)
        {
            _levelMarks[i].Opacity = i == _level ? 1 : 0;
        }
    }

    private void UpdateUndoButtons()
    {
        _undoButton.IsEnabled = _history.CanUndo;
        _redoButton.IsEnabled = _history.CanRedo;
    }

    // ---------------------------------------------------------------- yerleşim

    private void LayoutChrome()
    {
        if (_selection is null)
        {
            ShowHint();
        }
        else if (_toolbar.IsVisible || _status.IsVisible)
        {
            ShowToolbar();
        }
    }

    private Size Measure(Control c)
    {
        c.Measure(Size.Infinity);
        return c.DesiredSize;
    }

    private void Place(Control c, double x, double y)
    {
        var size = Measure(c);
        var bounds = _surface.Bounds.Size;
        Canvas.SetLeft(c, Math.Round(Math.Clamp(x, 4, Math.Max(4, bounds.Width - size.Width - 4))));
        Canvas.SetTop(c, Math.Round(Math.Clamp(y, 4, Math.Max(4, bounds.Height - size.Height - 4))));
    }

    /// <summary>Paneli seçimin altına (sığmazsa üstüne, o da olmazsa içine) sağa yaslı yerleştirir.</summary>
    private void PlaceNearSelection(Control c, double gap = 8)
    {
        if (_selection is not { } s)
        {
            return;
        }

        var d = ToDip(s);
        var size = Measure(c);
        var height = _surface.Bounds.Height;
        var y = d.Bottom + gap;
        if (y + size.Height > height - 4)
        {
            y = d.Top - size.Height - gap;
            if (y < 4)
            {
                y = d.Bottom - size.Height - gap;
            }
        }

        Place(c, d.Right - size.Width, y);
    }

    private void ShowToolbar()
    {
        HideHint();
        if (_busy)
        {
            _toolbar.IsVisible = false;
            _status.IsVisible = true;
            PlaceNearSelection(_status);
        }
        else
        {
            _status.IsVisible = false;
            _toolbar.IsVisible = _selection is not null;
            PlaceNearSelection(_toolbar);
        }

        UpdateSizeLabel();
    }

    private void HideToolbar()
    {
        _toolbar.IsVisible = false;
        HidePalette();
    }

    private void UpdateSizeLabel()
    {
        if (_selection is not { } s)
        {
            HideSizeLabel();
            return;
        }

        _sizeText.Text = $"{(int)s.Width} × {(int)s.Height}";
        _sizeLabel.IsVisible = true;
        var d = ToDip(s);
        var size = Measure(_sizeLabel);
        var y = d.Top - size.Height - 6;
        Place(_sizeLabel, d.Left, y < 4 ? d.Top + 6 : y);
    }

    private void HideSizeLabel() => _sizeLabel.IsVisible = false;

    private void TogglePalette()
    {
        if (IsPaletteOpen)
        {
            HidePalette();
            return;
        }

        _palette.IsVisible = true;
        var tb = new Rect(Canvas.GetLeft(_toolbar), Canvas.GetTop(_toolbar), _toolbar.Bounds.Width, _toolbar.Bounds.Height);
        var size = Measure(_palette);
        var below = tb.Bottom + 6;
        var anchor = _colorButton.TranslatePoint(new Point(0, 0), _ui) ?? tb.TopLeft;
        Place(_palette, anchor.X - 8, below + size.Height < _surface.Bounds.Height - 4 ? below : tb.Top - size.Height - 6);
    }

    private void HidePalette() => _palette.IsVisible = false;

    private void ShowHint()
    {
        if (_selection is not null && !_picking)
        {
            HideHint();
            return;
        }

        if (_picking)
        {
            SetHint(("Tık", "HEX kopyala"), ("Shift + tık", "RGB kopyala"), ("Esc", "çık"));
        }
        else
        {
            SetHint(("Sürükle", "alan seç"), ("Ctrl A", "tüm ekran"), ("I", "renk seçici"), ("Esc", "çık"));
        }

        _hint.IsVisible = true;
        var size = Measure(_hint);
        Place(_hint, (_surface.Bounds.Width - size.Width) / 2, 28);
    }

    private void HideHint() => _hint.IsVisible = false;

    private void SetHint(params (string Key, string Label)[] items)
    {
        _hintContent.Children.Clear();
        foreach (var (key, label) in items)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            item.Children.Add(new Border
            {
                BorderBrush = Forge.PanelBorderBrush,
                BorderThickness = new Thickness(1, 1, 1, 2),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(5, 1),
                Child = Forge.Mono(key, 11, Forge.TextBrush),
            });
            item.Children.Add(new TextBlock { Text = label, Foreground = Forge.TextMutedBrush, VerticalAlignment = VerticalAlignment.Center });
            _hintContent.Children.Add(item);
        }
    }

    // ---------------------------------------------------------------- renk seçici

    private void SetPicking(bool on)
    {
        _picking = on;
        _pickerExits = on && _selection is null;
        _pickerButton.IsChecked = on;
        _loupePanel.IsVisible = false;
        _surface.Cursor = CrossCursor;
        if (on)
        {
            HideToolbar();
            ShowHint();
        }
        else if (_selection is not null)
        {
            HideHint();
            ShowToolbar();
        }
        else
        {
            ShowHint();
        }

        _surface.InvalidateVisual();
    }

    private void UpdateLoupe(Point dip, Point px)
    {
        var x = _region.X + (int)Math.Clamp(px.X, 0, _region.Width - 1);
        var y = _region.Y + (int)Math.Clamp(px.Y, 0, _region.Height - 1);
        _loupe.Center = new PixelPoint(x, y);
        var (r, g, b) = _session.Image.GetPixel(x, y);
        _loupeText.Text = $"#{r:X2}{g:X2}{b:X2}";
        _loupePanel.IsVisible = true;
        var size = Measure(_loupePanel);
        var bounds = _surface.Bounds.Size;
        var lx = dip.X + 24 + size.Width > bounds.Width ? dip.X - 24 - size.Width : dip.X + 24;
        var ly = dip.Y + 24 + size.Height > bounds.Height ? dip.Y - 24 - size.Height : dip.Y + 24;
        Place(_loupePanel, lx, ly);
    }

    private async void PickColor(Point px, bool rgb)
    {
        var x = _region.X + (int)Math.Clamp(px.X, 0, _region.Width - 1);
        var y = _region.Y + (int)Math.Clamp(px.Y, 0, _region.Height - 1);
        var (r, g, b) = _session.Image.GetPixel(x, y);
        var text = rgb ? $"rgb({r}, {g}, {b})" : $"#{r:X2}{g:X2}{b:X2}";
        await _session.Host.CopyColorAsync(text, this);
        _session.Close();
    }

    // ---------------------------------------------------------------- eylemler

    private async void CopyAndClose()
    {
        if (_busy || ComposeBitmap() is not { } bitmap)
        {
            return;
        }

        CommitText();
        _busy = true;
        try
        {
            await _session.Host.CopyImageAsync(bitmap, this);
        }
        finally
        {
            _session.Close();
        }
    }

    private async void SaveSelection()
    {
        CommitText();
        if (_busy || ComposeBitmap() is not { } bitmap)
        {
            return;
        }

        _busy = true;
        _session.Hide();
        bool saved;
        try
        {
            saved = await _session.Host.SaveImageAsync(bitmap, this);
        }
        catch (Exception ex)
        {
            Log.Error("Kaydetme başarısız", ex);
            saved = false;
        }

        _busy = false;
        if (saved)
        {
            _session.Close();
        }
        else if (!_session.IsClosed)
        {
            _session.Show();
            ShowToolbar();
        }
    }

    private void PinSelection()
    {
        CommitText();
        if (_busy || _selection is not { } s || ComposeBitmap() is not { } bitmap)
        {
            return;
        }

        _session.Host.Pin(bitmap, SelectionScreenPosition(s));
        _session.Close();
    }

    private void RecognizeText() => RunBusy("Metin tanınıyor…", composed: false, img => _session.Host.RecognizeTextAsync(img, this));

    private void SearchImage() => RunBusy("Google Lens'e yükleniyor…", composed: true, img => _session.Host.SearchImageAsync(img));

    private void SearchText() => RunBusy("Metin okunuyor…", composed: false, img => _session.Host.SearchTextAsync(img));

    /// <summary>Uzun süren eylem: araç çubuğu yerine durum göstergesi; başarıda yakalama kapanır.</summary>
    private async void RunBusy(string status, bool composed, Func<ScreenImage, Task<bool>> action)
    {
        CommitText();
        if (_busy || _selection is null)
        {
            return;
        }

        ScreenImage? image;
        try
        {
            image = ComposeImage(composed);
        }
        catch (Exception ex)
        {
            Log.Error("Seçim görüntüsü oluşturulamadı", ex);
            return;
        }

        if (image is null)
        {
            return;
        }

        _busy = true;
        _statusText.Text = status;
        HidePalette();
        ShowToolbar();
        _surface.InvalidateVisual();
        var done = false;
        try
        {
            done = await action(image);
        }
        catch (Exception ex)
        {
            Log.Error($"Eylem başarısız: {status}", ex);
        }
        finally
        {
            _busy = false;
        }

        if (done)
        {
            _session.Close();
        }
        else if (!_session.IsClosed)
        {
            ShowToolbar();
            _surface.InvalidateVisual();
        }
    }

    // ---------------------------------------------------------------- küçük denetimler

    /// <summary>Dönen vurgu yayı.</summary>
    private sealed class Spinner : Control
    {
        private readonly DispatcherTimer _timer;
        private double _angle;

        public Spinner()
        {
            _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) =>
            {
                _angle = (_angle + 14) % 360;
                InvalidateVisual();
            });
            AttachedToVisualTree += (_, _) => _timer.Start();
            DetachedFromVisualTree += (_, _) => _timer.Stop();
        }

        public override void Render(DrawingContext context)
        {
            var r = Math.Min(Bounds.Width, Bounds.Height) / 2 - 1.5;
            var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
            context.DrawEllipse(null, new Pen(Forge.PanelBorderBrush, 2), c, r, r);
            var a0 = _angle * Math.PI / 180;
            var a1 = a0 + Math.PI * 0.6;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0)), false);
                ctx.ArcTo(new Point(c.X + r * Math.Cos(a1), c.Y + r * Math.Sin(a1)), new Size(r, r), 0, false, SweepDirection.Clockwise);
                ctx.EndFigure(false);
            }

            context.DrawGeometry(null, new Pen(Forge.AccentBrush, 2, lineCap: PenLineCap.Round), g);
        }
    }

    /// <summary>İmlecin çevresindeki 11×11 pikseli büyüterek gösterir.</summary>
    private sealed class Loupe : Control
    {
        private const int Cells = 11;
        private readonly ScreenImage _image;
        private PixelPoint _center;

        public Loupe(ScreenImage image) => _image = image;

        public PixelPoint Center
        {
            get => _center;
            set
            {
                _center = value;
                InvalidateVisual();
            }
        }

        public override void Render(DrawingContext context)
        {
            var cell = Math.Floor(Math.Min(Bounds.Width, Bounds.Height) / Cells);
            for (var j = 0; j < Cells; j++)
            {
                for (var i = 0; i < Cells; i++)
                {
                    var (r, g, b) = _image.GetPixel(_center.X + i - Cells / 2, _center.Y + j - Cells / 2);
                    context.DrawRectangle(new SolidColorBrush(Color.FromRgb(r, g, b)), null, new Rect(i * cell, j * cell, cell, cell));
                }
            }

            var mid = Cells / 2 * cell;
            context.DrawRectangle(null, new Pen(Brushes.Black, 3), new Rect(mid, mid, cell, cell));
            context.DrawRectangle(null, new Pen(Forge.AccentBrush, 1.5), new Rect(mid, mid, cell, cell));
            context.DrawRectangle(null, new Pen(Forge.PanelBorderBrush, 1), new Rect(0.5, 0.5, cell * Cells - 1, cell * Cells - 1));
        }
    }
}
