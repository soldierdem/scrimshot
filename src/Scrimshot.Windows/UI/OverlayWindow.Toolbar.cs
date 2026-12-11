using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Scrimshot.Core;
using Scrimshot.Services;
using Scrimshot.UI.Annotations;

namespace Scrimshot.UI;

/// <summary>Seçimin yanında beliren yüzen araç çubuğu ve renk/kalınlık paleti.</summary>
public partial class OverlayWindow
{
    private static readonly (string Name, Color Color)[] PaletteColors =
    [
        ("Kırmızı", Color.FromRgb(0xE5, 0x39, 0x35)),
        ("Turuncu", Color.FromRgb(0xF2, 0x70, 0x1D)),
        ("Sarı", Color.FromRgb(0xF5, 0xC5, 0x18)),
        ("Yeşil", Color.FromRgb(0x2E, 0xB8, 0x5C)),
        ("Mavi", Color.FromRgb(0x1E, 0x88, 0xE5)),
        ("Mor", Color.FromRgb(0x8E, 0x44, 0xD6)),
        ("Beyaz", Color.FromRgb(0xFF, 0xFF, 0xFF)),
        ("Siyah", Color.FromRgb(0x11, 0x11, 0x11)),
    ];

    private readonly Dictionary<AnnotationTool, RadioButton> _toolButtons = new();
    private readonly List<RadioButton> _swatches = new();
    private readonly List<RadioButton> _thicknessButtons = new();
    private ToggleButton? _pickerButton;
    private Button? _undoButton;
    private Button? _redoButton;
    private Border? _colorChip;

    private void BuildToolbar()
    {
        AddTool(AnnotationTool.Select, Icons.Select, "Seç / taşı", "V");
        AddTool(AnnotationTool.Rectangle, Icons.Rectangle, "Dikdörtgen · Shift ile kare", "R");
        AddTool(AnnotationTool.Arrow, Icons.Arrow, "Ok · Shift ile 45°", "A");
        AddTool(AnnotationTool.Line, Icons.Line, "Çizgi · Shift ile 45°", "L");
        AddTool(AnnotationTool.Pen, Icons.Pen, "Kalem", "P");
        AddTool(AnnotationTool.Highlighter, Icons.Highlighter, "Fosforlu kalem", "H");
        AddTool(AnnotationTool.Text, Icons.Text, "Metin · Enter bitirir, Shift+Enter yeni satır", "T");
        AddTool(AnnotationTool.Step, Icons.Step, "Adım numarası", "N");
        AddTool(AnnotationTool.Blur, Icons.Blur, "Bulanıklaştır", "B");
        AddTool(AnnotationTool.Pixelate, Icons.Pixelate, "Pikselleştir", "X");

        AddSeparator(ToolbarPanel);

        // Renk düğmesi: seçili rengin küçük kare örneği.
        _colorChip = new Border
        {
            Width = 14,
            Height = 14,
            CornerRadius = new CornerRadius(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
        };
        var colorButton = CreateButton(_colorChip, "Renk ve kalınlık");
        colorButton.Click += (_, _) => TogglePalette();
        ToolbarPanel.Children.Add(colorButton);

        _undoButton = CreateButton(Icons.Create(Icons.Undo), Tip("Geri al", "Ctrl+Z"));
        _undoButton.Click += (_, _) => _history.Undo();
        _redoButton = CreateButton(Icons.Create(Icons.Redo), Tip("Yinele", "Ctrl+Y"));
        _redoButton.Click += (_, _) => _history.Redo();
        ToolbarPanel.Children.Add(_undoButton);
        ToolbarPanel.Children.Add(_redoButton);

        AddSeparator(ToolbarPanel);

        _pickerButton = new ToggleButton
        {
            Style = (Style)FindResource("ToolbarButtonStyle"),
            Content = Icons.Create(Icons.Picker),
            ToolTip = Tip("Renk seçici", "I"),
        };
        _pickerButton.Click += (_, _) => TogglePicker();
        ToolbarPanel.Children.Add(_pickerButton);
        AddAction(Icons.Ocr, Tip("Metni kopyala (OCR)", "Ctrl+T"), RecognizeText);

        // Web araması: menü yerine iki doğrudan düğme (tek tık).
        AddAction(Icons.ImageSearch, Tip("Görseli ara · Google Lens", "Ctrl+G"), SearchImage);
        var textSearchButton = CreateButton(Icons.Create(Icons.TextSearch), Tip(TextSearchTitle(), "Ctrl+Shift+G"));
        textSearchButton.Click += (_, _) => SearchText();
        // Motor Ayarlar'dan değişebileceği için ipucu her açılışta güncellenir.
        textSearchButton.ToolTipOpening += (_, _) => textSearchButton.ToolTip = Tip(TextSearchTitle(), "Ctrl+Shift+G");
        ToolbarPanel.Children.Add(textSearchButton);

        AddAction(Icons.Pin, Tip("Ekrana sabitle", "Ctrl+P"), PinSelection);
        AddAction(Icons.Save, Tip("Kaydet", "Ctrl+S"), SaveSelection);

        AddSeparator(ToolbarPanel);

        AddAction(Icons.Close, Tip("Kapat", "Esc"), Cancel);

        var copyContent = new StackPanel { Orientation = Orientation.Horizontal };
        copyContent.Children.Add(Icons.Create(Icons.Copy, 15, 2.0));
        copyContent.Children.Add(new TextBlock { Text = "Kopyala", Margin = new Thickness(6, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
        var copyButton = new Button
        {
            Style = (Style)FindResource("ToolbarPrimaryButtonStyle"),
            Content = copyContent,
            ToolTip = Tip("Panoya kopyala ve kapat", "Ctrl+C · Enter"),
        };
        copyButton.Click += (_, _) => CopyAndClose();
        ToolbarPanel.Children.Add(copyButton);

        BuildPalette();
        SyncToolButtons();
        SyncColorButton();
        SyncThicknessButtons();
        UpdateToolbarState();
    }

    private string TextSearchTitle() => $"Metni ara · {SearchEngines.DisplayName(_settings.Current.SearchEngine)}";

    private void BuildPalette()
    {
        foreach (var (name, color) in PaletteColors)
        {
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("SwatchButtonStyle"),
                Background = new SolidColorBrush(color),
                ToolTip = name,
                Tag = color,
                GroupName = "OverlaySwatches",
            };
            swatch.Click += (_, _) => SetColor(color);
            _swatches.Add(swatch);
            PaletteStack.Children.Add(swatch);
        }

        AddSeparator(PaletteStack);

        // Kalınlık: artan kalınlıkta yatay çizgiler.
        string[] names = ["İnce", "Orta", "Kalın"];
        for (var i = 0; i < StrokeLevels.Length; i++)
        {
            var level = i;
            var bar = new Rectangle
            {
                Width = 14,
                Height = 2 + i * 2,
                Fill = (Brush)FindResource("TextPrimaryBrush"),
            };
            var button = new RadioButton
            {
                Style = (Style)FindResource("ToolbarButtonStyle"),
                Content = bar,
                ToolTip = names[i],
                GroupName = "OverlayThickness",
                Width = 28,
                Height = 28,
            };
            button.Click += (_, _) => SetThickness(level);
            _thicknessButtons.Add(button);
            PaletteStack.Children.Add(button);
        }
    }

    private void AddTool(AnnotationTool tool, string icon, string tooltip, string key)
    {
        var button = new RadioButton
        {
            Style = (Style)FindResource("ToolbarButtonStyle"),
            Content = Icons.Create(icon),
            ToolTip = Tip(tooltip, key),
            GroupName = "OverlayTools",
        };
        button.Click += (_, _) => SetTool(tool);
        _toolButtons[tool] = button;
        ToolbarPanel.Children.Add(button);
    }

    private void AddAction(string icon, object tooltip, Action action)
    {
        var button = CreateButton(Icons.Create(icon), tooltip);
        button.Click += (_, _) => action();
        ToolbarPanel.Children.Add(button);
    }

    private Button CreateButton(object content, object tooltip) => new()
    {
        Style = (Style)FindResource("ToolbarButtonStyle"),
        Content = content,
        ToolTip = tooltip,
    };

    /// <summary>"Açıklama   KISAYOL" biçiminde, kısayolu eş aralıklı yazıyla gösteren araç ipucu.</summary>
    private FrameworkElement Tip(string text, string shortcut)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(new TextBlock
        {
            Text = shortcut,
            Margin = new Thickness(10, 0, 0, 0),
            FontFamily = (FontFamily)FindResource("MonoFont"),
            FontSize = 11,
            Foreground = (Brush)FindResource("AccentHoverBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        return panel;
    }

    private static void AddSeparator(Panel panel) => panel.Children.Add(new Border
    {
        Width = 1,
        Height = 18,
        Margin = new Thickness(4, 0, 4, 0),
        Background = new SolidColorBrush(Color.FromRgb(0x3B, 0x36, 0x32)),
        VerticalAlignment = VerticalAlignment.Center,
    });

    private void TogglePalette()
    {
        if (PalettePanel.Visibility == Visibility.Visible)
        {
            PalettePanel.Visibility = Visibility.Collapsed;
            return;
        }

        PalettePanel.Visibility = Visibility.Visible;
        PlacePalette();
    }

    /// <summary>Paleti araç çubuğunun hemen altına (sığmazsa üstüne) yerleştirir.</summary>
    private void PlacePalette()
    {
        if (_capture is null || Toolbar.Visibility != Visibility.Visible)
        {
            PalettePanel.Visibility = Visibility.Collapsed;
            return;
        }

        var left = Canvas.GetLeft(Toolbar);
        var top = Canvas.GetTop(Toolbar);
        var tb = Toolbar.DesiredSize;
        var anchor = new Rect(left, top, tb.Width, tb.Height);
        var monitor = _capture.MonitorAt(new Point(anchor.Left + anchor.Width / 2, anchor.Top + anchor.Height / 2));
        ApplyChromeScale(PalettePanel, monitor.Scale);
        PalettePanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var pos = PlacementHelper.Place(anchor, PalettePanel.DesiredSize, monitor.Bounds.ToRect(), 4 * monitor.Scale,
            PlacementSlot.BelowStart, PlacementSlot.AboveStart, PlacementSlot.BelowEnd, PlacementSlot.AboveEnd);
        Canvas.SetLeft(PalettePanel, Math.Round(pos.X));
        Canvas.SetTop(PalettePanel, Math.Round(pos.Y));
    }

    private void SyncToolButtons()
    {
        foreach (var (tool, button) in _toolButtons)
        {
            button.IsChecked = tool == _tool && !_pickerActive;
        }

        if (_pickerButton is not null)
        {
            _pickerButton.IsChecked = _pickerActive;
        }
    }

    private void SyncColorButton()
    {
        if (_colorChip is not null)
        {
            _colorChip.Background = new SolidColorBrush(_color);
        }

        foreach (var swatch in _swatches)
        {
            swatch.IsChecked = swatch.Tag is Color c && c == _color;
        }
    }

    private void SyncThicknessButtons()
    {
        for (var i = 0; i < _thicknessButtons.Count; i++)
        {
            _thicknessButtons[i].IsChecked = i == _thicknessLevel;
        }
    }

    private void UpdateToolbarState()
    {
        if (_undoButton is not null)
        {
            _undoButton.IsEnabled = _history.CanUndo;
        }

        if (_redoButton is not null)
        {
            _redoButton.IsEnabled = _history.CanRedo;
        }
    }

}
