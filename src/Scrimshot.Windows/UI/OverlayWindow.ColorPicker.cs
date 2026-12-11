using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using Scrimshot.Core;

namespace Scrimshot.UI;

/// <summary>Büyüteçli (piksel ızgaralı) renk seçici / pipet.</summary>
public partial class OverlayWindow
{
    private const int LoupeCells = 15;   // tek sayı: ortadaki hücre seçili piksel
    private const int LoupeZoom = 9;     // hücre başına DIP
    private static readonly Color LoupeOutOfBoundsColor = Color.FromRgb(0x14, 0x13, 0x12);

    private readonly byte[] _loupePixels = new byte[LoupeCells * LoupeCells * 4];
    private WriteableBitmap? _loupeBitmap;
    private bool _pickerActive;
    private bool _pickerExitsOverlay;
    private Border? _loupeSwatch;
    private TextBlock? _loupeHex;
    private TextBlock? _loupeRgb;
    private TextBlock? _loupePos;
    private Color _loupeColor;

    private void BuildLoupe()
    {
        var size = LoupeCells * LoupeZoom;
        _loupeBitmap = new WriteableBitmap(LoupeCells, LoupeCells, 96, 96, PixelFormats.Bgr32, null);

        var zoomed = new Image { Width = size, Height = size, Source = _loupeBitmap, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(zoomed, BitmapScalingMode.NearestNeighbor);

        // Piksel ızgarası
        var grid = new GeometryGroup();
        for (var i = 1; i < LoupeCells; i++)
        {
            grid.Children.Add(new LineGeometry(new Point(i * LoupeZoom, 0), new Point(i * LoupeZoom, size)));
            grid.Children.Add(new LineGeometry(new Point(0, i * LoupeZoom), new Point(size, i * LoupeZoom)));
        }

        grid.Freeze();
        var gridPath = new Path { Data = grid, Stroke = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)), StrokeThickness = 1 };

        var center = (LoupeCells / 2) * LoupeZoom;
        var centerOuter = new Rectangle
        {
            Width = LoupeZoom + 2,
            Height = LoupeZoom + 2,
            Stroke = Brushes.Black,
            StrokeThickness = 1,
        };
        var centerInner = new Rectangle
        {
            Width = LoupeZoom,
            Height = LoupeZoom,
            Stroke = (Brush)FindResource("AccentBrush"),
            StrokeThickness = 1,
        };
        Canvas.SetLeft(centerOuter, center - 1);
        Canvas.SetTop(centerOuter, center - 1);
        Canvas.SetLeft(centerInner, center);
        Canvas.SetTop(centerInner, center);

        var canvas = new Canvas { Width = size, Height = size, ClipToBounds = true };
        canvas.Children.Add(zoomed);
        canvas.Children.Add(gridPath);
        canvas.Children.Add(centerOuter);
        canvas.Children.Add(centerInner);

        _loupeSwatch = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var mono = (FontFamily)FindResource("MonoFont");
        var primary = (Brush)FindResource("TextPrimaryBrush");
        var secondary = (Brush)FindResource("TextSecondaryBrush");
        _loupeHex = new TextBlock { FontFamily = mono, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = primary };
        _loupeRgb = new TextBlock { FontFamily = mono, FontSize = 11, Foreground = secondary };
        _loupePos = new TextBlock { FontFamily = mono, FontSize = 10, Foreground = secondary, Margin = new Thickness(0, 4, 0, 0) };

        var texts = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        texts.Children.Add(_loupeHex);
        texts.Children.Add(_loupeRgb);
        var infoRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        infoRow.Children.Add(_loupeSwatch);
        infoRow.Children.Add(texts);

        var hint = new TextBlock
        {
            Text = "tık → HEX   ⇧ tık → RGB",
            FontSize = 10,
            Foreground = secondary,
            Margin = new Thickness(0, 6, 0, 0),
            FontFamily = (FontFamily)FindResource("UiFont"),
        };

        var stack = new StackPanel();
        stack.Children.Add(new Border
        {
            Child = canvas,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x4A, 0x45, 0x40)),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
        });
        stack.Children.Add(infoRow);
        stack.Children.Add(_loupePos);
        stack.Children.Add(hint);

        Loupe.Children.Add(new Border
        {
            Style = (Style)FindResource("OverlayPanelStyle"),
            Padding = new Thickness(6),
            Child = stack,
        });
    }

    private void TogglePicker()
    {
        if (_pickerActive)
        {
            if (_pickerExitsOverlay)
            {
                Cancel();
            }
            else
            {
                ExitPicker();
            }
        }
        else
        {
            EnterPicker(exitsOverlay: false);
        }
    }

    private void EnterPicker(bool exitsOverlay)
    {
        CommitTextEdit();
        _pickerActive = true;
        _pickerExitsOverlay = exitsOverlay;
        PalettePanel.Visibility = Visibility.Collapsed;
        Loupe.Visibility = Visibility.Visible;
        Cursor = System.Windows.Input.Cursors.Cross;
        SyncToolButtons();
        UpdateLoupe(CursorInCanvas());
        if (_selection is null)
        {
            UpdateHint(CursorInCanvas(), force: true);
        }
    }

    private void ExitPicker()
    {
        _pickerActive = false;
        _pickerExitsOverlay = false;
        Loupe.Visibility = Visibility.Collapsed;
        SyncToolButtons();
        if (_selection is null)
        {
            UpdateHint(CursorInCanvas(), force: true);
        }
    }

    private void UpdateLoupe(Point p)
    {
        if (_capture is null || _loupeBitmap is null || _loupeHex is null || _loupeRgb is null || _loupeSwatch is null || _loupePos is null)
        {
            return;
        }

        var x = Math.Clamp((int)Math.Floor(p.X), 0, _capture.LocalBounds.Width - 1);
        var y = Math.Clamp((int)Math.Floor(p.Y), 0, _capture.LocalBounds.Height - 1);
        var half = LoupeCells / 2;

        // Ekran kenarlarında bile seçili piksel her zaman büyütecin tam ortasında kalır (sündürme/kayma olmaz).
        BitmapHelper.CopyPaddedRegion(_capture.Image, x - half, y - half, LoupeCells, LoupeCells, _loupePixels, LoupeOutOfBoundsColor);
        _loupeBitmap.WritePixels(new Int32Rect(0, 0, LoupeCells, LoupeCells), _loupePixels, LoupeCells * 4, 0);

        var centerIdx = (half * LoupeCells + half) * 4;
        _loupeColor = Color.FromRgb(_loupePixels[centerIdx + 2], _loupePixels[centerIdx + 1], _loupePixels[centerIdx]);
        _loupeSwatch.Background = new SolidColorBrush(_loupeColor);
        _loupeHex.Text = ToHex(_loupeColor);
        _loupeRgb.Text = $"rgb({_loupeColor.R}, {_loupeColor.G}, {_loupeColor.B})";
        _loupePos.Text = $"X {x + _capture.VirtualBounds.X}  Y {y + _capture.VirtualBounds.Y}";

        var monitor = _capture.MonitorAt(new Point(x, y));
        ApplyChromeScale(Loupe, monitor.Scale);
        Loupe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = Loupe.DesiredSize;
        var offset = 22 * monitor.Scale;
        var b = monitor.Bounds;
        var lx = x + offset + size.Width <= b.Right ? x + offset : x - offset - size.Width;
        var ly = y + offset + size.Height <= b.Bottom ? y + offset : y - offset - size.Height;
        var pos = PlacementHelper.Clamp(new Point(lx, ly), size, b.ToRect());
        Canvas.SetLeft(Loupe, Math.Round(pos.X));
        Canvas.SetTop(Loupe, Math.Round(pos.Y));
    }

    private void PickColor(Point p, bool asRgb)
    {
        UpdateLoupe(p);
        var color = _loupeColor;
        var text = asRgb ? $"rgb({color.R}, {color.G}, {color.B})" : ToHex(color);

        if (_pickerExitsOverlay)
        {
            EndSession();
        }
        else
        {
            SetColor(color);
            ExitPicker();
        }

        _actions.CopyText(text, $"{text} panoya kopyalandı");
    }

    private static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
