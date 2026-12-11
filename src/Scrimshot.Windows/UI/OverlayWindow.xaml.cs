using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Scrimshot.Core;
using Scrimshot.Core.Native;
using Scrimshot.Models;
using Scrimshot.Services;
using Scrimshot.UI.Annotations;

namespace Scrimshot.UI;

/// <summary>Yakalama ekranının açılış modu.</summary>
public enum CaptureMode
{
    /// <summary>Alan seç, işaretle, kopyala/kaydet/pinle.</summary>
    Region,

    /// <summary>Doğrudan renk seçici (pipet) ile başla; renk seçilince kapan.</summary>
    ColorPicker,
}

/// <summary>
/// Tüm monitörleri kapsayan, dondurulmuş ekran görüntüsü üzerinde çalışan yakalama penceresi.
/// Tek örnek olarak oluşturulur ve her yakalamada yeniden kullanılır (anında açılış).
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly IImageActions _actions;
    private readonly SettingsService _settings;
    private readonly AnnotationHistory _history = new();
    private readonly DispatcherTimer _uncloakSafety;

    private CapturedScreen? _capture;
    private IntPtr _hwnd;
    private double _deviceScale = 1.0;
    private bool _allowClose;
    private bool _busy;
    private CancellationTokenSource? _busyCts;
    private int _sessionGeneration;
    private int _uncloakFrames;
    private bool _cloaked;

    public OverlayWindow(IImageActions actions, SettingsService settings)
    {
        _actions = actions;
        _settings = settings;
        InitializeComponent();

        DimPath.Data = new GeometryGroup
        {
            FillRule = FillRule.EvenOdd,
            Children = { _dimOuter, _dimHole },
        };

        Layer.Items = _history.Items;
        _history.Changed += () =>
        {
            Layer.InvalidateVisual();
            UpdateToolbarState();
        };

        _uncloakSafety = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _uncloakSafety.Tick += (_, _) => Uncloak();

        BuildHandles();
        BuildToolbar();
        BuildLoupe();
    }

    /// <summary>Yakalama oturumu bittiğinde (kopyala/kaydet/iptal) tetiklenir.</summary>
    public event EventHandler? CaptureEnded;

    public bool IsSessionActive => IsVisible || _busy;

    /// <summary>Pencere tutamacını önceden oluşturur (ilk yakalamadaki gecikmeyi azaltır).</summary>
    public void Prewarm() => EnsureHwnd();

    public void Begin(CapturedScreen capture, CaptureMode mode)
    {
        _sessionGeneration++;
        _capture = capture;
        var w = capture.LocalBounds.Width;
        var h = capture.LocalBounds.Height;

        ResetSessionState();

        PixelCanvas.Width = w;
        PixelCanvas.Height = h;
        ScreenImage.Width = w;
        ScreenImage.Height = h;
        ScreenImage.Source = capture.Image;
        Layer.Width = w;
        Layer.Height = h;
        _dimOuter.Rect = new Rect(0, 0, w, h);
        _dimHole.Rect = Rect.Empty;

        EnsureHwnd();
        WindowHelper.SetBounds(_hwnd, capture.VirtualBounds, topmost: true);
        UpdateDeviceScale();

        if (mode == CaptureMode.ColorPicker)
        {
            EnterPicker(exitsOverlay: true);
        }

        var cursor = CursorInCanvas();
        UpdateHint(cursor, force: true);
        UpdateSelectionVisuals();
        if (_pickerActive)
        {
            UpdateLoupe(cursor);
        }

        ShowCloaked();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            // Alt+F4 vb. → pencereyi yok etme, oturumu iptal et.
            e.Cancel = true;
            Cancel();
        }

        base.OnClosing(e);
    }

    /// <summary>Uygulama kapanırken pencereyi gerçekten kapatır.</summary>
    public void Shutdown()
    {
        _allowClose = true;
        Close();
    }

    private void EnsureHwnd()
    {
        if (_hwnd != IntPtr.Zero)
        {
            return;
        }

        _hwnd = WindowHelper.EnsureHandle(this);
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_DPICHANGED)
        {
            // Pencere birden çok monitöre yayılıyor; WPF'in pencereyi yeniden boyutlandırmasını engelle.
            // Ancak DPI ölçeği değiştiyse PixelScale'i güncel tut.
            Dispatcher.BeginInvoke(UpdateDeviceScale);
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void UpdateDeviceScale()
    {
        var source = PresentationSource.FromVisual(this);
        _deviceScale = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        if (_deviceScale <= 0)
        {
            _deviceScale = 1.0;
        }

        PixelScale.ScaleX = 1.0 / _deviceScale;
        PixelScale.ScaleY = 1.0 / _deviceScale;
    }

    private void ShowCloaked()
    {
        _cloaked = true;
        WindowHelper.SetCloak(_hwnd, true);
        Show();
        WindowHelper.SetBounds(_hwnd, _capture!.VirtualBounds, topmost: true);
        UpdateDeviceScale();
        WindowHelper.ForceForeground(this);
        Keyboard.Focus(this);

        _uncloakFrames = 0;
        CompositionTarget.Rendering -= OnRenderingUncloak;
        CompositionTarget.Rendering += OnRenderingUncloak;
        _uncloakSafety.Stop();
        _uncloakSafety.Start();
    }

    private void OnRenderingUncloak(object? sender, EventArgs e)
    {
        // İlk iki kare çizildikten sonra göster: eski oturumun görüntüsü veya siyah kare asla görünmez.
        if (++_uncloakFrames >= 2)
        {
            Uncloak();
        }
    }

    private void Uncloak()
    {
        CompositionTarget.Rendering -= OnRenderingUncloak;
        _uncloakSafety.Stop();
        if (!_cloaked)
        {
            return;
        }

        _cloaked = false;
        WindowHelper.SetCloak(_hwnd, false);
        if (IsVisible)
        {
            WindowHelper.ForceForeground(this);
            Keyboard.Focus(this);
        }
    }

    /// <summary>Oturumu iptal eder (Esc).</summary>
    public void Cancel() => EndSession();

    private void EndSession()
    {
        _sessionGeneration++;
        _busyCts?.Cancel();
        _busyCts = null;
        CancelTextEdit();
        CompositionTarget.Rendering -= OnRenderingUncloak;
        _uncloakSafety.Stop();
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        Hide();
        if (_cloaked)
        {
            _cloaked = false;
            WindowHelper.SetCloak(_hwnd, false);
        }

        // Büyük ekran görüntüsünü bırak; bellek arka planda iade edilir.
        ScreenImage.Source = null;
        _capture = null;
        ResetSessionState();
        Layer.InvalidateVisual();
        CaptureEnded?.Invoke(this, EventArgs.Empty);
    }

    private void ResetSessionState()
    {
        _selection = null;
        _drag = DragMode.None;
        _activeAnnotation = null;
        Layer.Active = null;
        _history.Clear();
        _tool = AnnotationTool.Select;
        _pickerActive = false;
        _pickerExitsOverlay = false;
        _busy = false;
        _hintMonitor = null;
        StopSpinner();
        PalettePanel.Visibility = Visibility.Collapsed;
        Loupe.Visibility = Visibility.Collapsed;
        HintPanel.Visibility = Visibility.Visible;
        SyncToolButtons();
    }

    /// <summary>Kaydet penceresi açılırken yakalama ekranını geçici olarak gizler.</summary>
    private void HideTemporarily() => Hide();

    private void ShowAgain()
    {
        if (_capture is null)
        {
            return;
        }

        ShowCloaked();
    }

    // ------------------------------------------------------------------ Eylemler

    private BitmapSource? ComposeSelection()
    {
        if (_capture is null || _selection is not PixelRect sel || sel.IsEmpty)
        {
            return null;
        }

        CommitTextEdit();
        return AnnotationRenderer.Render(_capture.Image, sel, _history.Items);
    }

    private void CopyAndClose()
    {
        var image = ComposeSelection();
        if (image is null)
        {
            return;
        }

        EndSession();
        _actions.CopyImage(image);
    }

    private void SaveSelection()
    {
        var image = ComposeSelection();
        if (image is null)
        {
            return;
        }

        HideTemporarily();
        if (_actions.SaveImage(image))
        {
            EndSession();
        }
        else
        {
            ShowAgain();
        }
    }

    private void PinSelection()
    {
        var image = ComposeSelection();
        if (image is null || _capture is null || _selection is not PixelRect sel)
        {
            return;
        }

        var screenRect = sel.Offset(_capture.VirtualBounds.X, _capture.VirtualBounds.Y);
        EndSession();
        _actions.PinImage(image, screenRect);
    }

    private void RecognizeText() =>
        RunBusyAction("Metin okunuyor", composed: false, _actions.CopyTextFromImageAsync);

    /// <summary>Seçimi (işaretlemeleriyle birlikte) Google Lens'te arar.</summary>
    private void SearchImage() =>
        RunBusyAction("Google Lens'e gönderiliyor", composed: true, _actions.SearchImageOnWebAsync);

    /// <summary>Seçimdeki metni okuyup arama motorunda arar.</summary>
    private void SearchText() =>
        RunBusyAction("Metin okunuyor, arama hazırlanıyor", composed: false, _actions.SearchTextOnWebAsync);

    /// <summary>
    /// Uzun süren bir eylemi yakalama ekranı açıkken çalıştırır; başarılıysa oturumu kapatır,
    /// başarısızsa kullanıcı seçimini kaybetmeden yeniden deneyebilir.
    /// </summary>
    /// <param name="composed">true: işaretlemeler dahil görüntü; false: ham ekran (OCR için daha temiz).</param>
    private async void RunBusyAction(string status, bool composed, Func<BitmapSource, CancellationToken, Task<bool>> action)
    {
        if (_busy || _capture is null || _selection is not PixelRect sel || sel.IsEmpty)
        {
            return;
        }

        CommitTextEdit();
        var image = composed ? ComposeSelection() : BitmapHelper.Crop(_capture.Image, sel);
        if (image is null)
        {
            return;
        }

        var generation = _sessionGeneration;
        using var cts = new CancellationTokenSource();
        _busyCts = cts;
        PalettePanel.Visibility = Visibility.Collapsed;
        _busy = true;
        ShowStatus(status);
        var succeeded = false;
        try
        {
            succeeded = await action(image, cts.Token);
        }
        catch (OperationCanceledException)
        {
            succeeded = false;
        }
        finally
        {
            if (ReferenceEquals(_busyCts, cts))
            {
                _busyCts = null;
            }

            if (generation == _sessionGeneration)
            {
                _busy = false;
            }
        }

        if (generation != _sessionGeneration)
        {
            return;
        }

        if (succeeded && !cts.IsCancellationRequested)
        {
            EndSession();
            return;
        }

        if (IsVisible)
        {
            HideStatus();
        }
    }

    // ------------------------------------------------------------------ Klavye

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_busy)
        {
            if (e.Key == Key.Escape)
            {
                _busyCts?.Cancel();
            }

            e.Handled = true;
            return;
        }

        if (_textBox is not null && _textBox.IsKeyboardFocusWithin)
        {
            return; // Metin kutusu kendi tuşlarını işler.
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        var ctrl = mods.HasFlag(ModifierKeys.Control);
        var shift = mods.HasFlag(ModifierKeys.Shift);
        e.Handled = HandleKey(key, ctrl, shift, mods);
    }

    private bool HandleKey(Key key, bool ctrl, bool shift, ModifierKeys mods)
    {
        switch (key)
        {
            case Key.Escape:
                if (_pickerActive && !_pickerExitsOverlay)
                {
                    ExitPicker();
                }
                else if (PalettePanel.Visibility == Visibility.Visible)
                {
                    PalettePanel.Visibility = Visibility.Collapsed;
                }
                else if (_drag != DragMode.None)
                {
                    CancelDrag();
                }
                else
                {
                    Cancel();
                }

                return true;
            case Key.Enter:
                CopyAndClose();
                return true;
            case Key.C when ctrl:
                CopyAndClose();
                return true;
            case Key.S when ctrl:
                SaveSelection();
                return true;
            case Key.P when ctrl:
                PinSelection();
                return true;
            case Key.T when ctrl:
                RecognizeText();
                return true;
            case Key.G when ctrl && shift:
                SearchText();
                return true;
            case Key.G when ctrl:
                SearchImage();
                return true;
            case Key.Z when ctrl && shift:
            case Key.Y when ctrl:
                _history.Redo();
                return true;
            case Key.Z when ctrl:
                _history.Undo();
                return true;
            case Key.A when ctrl:
                SelectMonitorUnderCursor();
                return true;
            case Key.Left or Key.Right or Key.Up or Key.Down:
                NudgeSelection(key, shift ? 10 : 1, resize: ctrl);
                return true;
        }

        if (mods != ModifierKeys.None && mods != ModifierKeys.Shift)
        {
            return false;
        }

        if (key == Key.I)
        {
            TogglePicker();
            return true;
        }

        var tool = key switch
        {
            Key.V => AnnotationTool.Select,
            Key.R => AnnotationTool.Rectangle,
            Key.A => AnnotationTool.Arrow,
            Key.L => AnnotationTool.Line,
            Key.P => AnnotationTool.Pen,
            Key.H => AnnotationTool.Highlighter,
            Key.T => AnnotationTool.Text,
            Key.N => AnnotationTool.Step,
            Key.B => AnnotationTool.Blur,
            Key.X => AnnotationTool.Pixelate,
            _ => (AnnotationTool?)null,
        };

        if (tool is AnnotationTool t)
        {
            SetTool(t);
            return true;
        }

        return false;
    }

    // ------------------------------------------------------------------ Fare

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_busy || _capture is null || IsInChrome(e.OriginalSource as DependencyObject))
        {
            return;
        }

        PalettePanel.Visibility = Visibility.Collapsed;
        if (_textBox is not null)
        {
            CommitTextEdit();
            e.Handled = true;
            return;
        }

        var p = PixelPoint(e);
        if (_pickerActive)
        {
            PickColor(p, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            e.Handled = true;
            return;
        }

        OnPointerDown(p, e.ClickCount);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_busy || _capture is null)
        {
            return;
        }

        var p = PixelPoint(e);
        if (_pickerActive)
        {
            UpdateLoupe(p);
            return;
        }

        OnPointerMove(p, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_busy || _capture is null)
        {
            return;
        }

        OnPointerUp(PixelPoint(e), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        if (_busy || _capture is null)
        {
            return;
        }

        e.Handled = true;
        if (_pickerActive && !_pickerExitsOverlay)
        {
            ExitPicker();
        }
        else if (_textBox is not null)
        {
            CommitTextEdit();
        }
        else if (_drag != DragMode.None)
        {
            CancelDrag();
        }
        else if (_selection is not null && _history.Items.Count == 0)
        {
            ClearSelection();
        }
        else if (_selection is null)
        {
            Cancel();
        }
    }

    private Point PixelPoint(MouseEventArgs e) => e.GetPosition(PixelCanvas);

    private Point CursorInCanvas()
    {
        if (_capture is null)
        {
            return default;
        }

        var c = ScreenService.GetCursorPosition();
        return new Point(c.X - _capture.VirtualBounds.X, c.Y - _capture.VirtualBounds.Y);
    }

    /// <summary>Tıklanan öğe araç çubuğu, palet veya metin kutusu içinde mi?</summary>
    private bool IsInChrome(DependencyObject? source)
    {
        while (source is not null)
        {
            if (ReferenceEquals(source, Toolbar) || ReferenceEquals(source, PalettePanel) || ReferenceEquals(source, _textBox))
            {
                return true;
            }

            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }

        return false;
    }

    /// <summary>İpucu çubuğunu "tuş — açıklama" çiftleriyle doldurur.</summary>
    private void SetHint(params (string Key, string Label)[] items)
    {
        StopSpinner();
        HintContent.Children.Clear();
        foreach (var (key, label) in items)
        {
            HintContent.Children.Add(new Border
            {
                Style = (Style)FindResource("KeycapStyle"),
                Child = new TextBlock
                {
                    Text = key,
                    FontFamily = (FontFamily)FindResource("MonoFont"),
                    FontSize = 11,
                    Foreground = (Brush)FindResource("TextPrimaryBrush"),
                },
            });
            HintContent.Children.Add(new TextBlock
            {
                Text = label,
                Margin = new Thickness(0, 0, 14, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
    }

    private System.Windows.Shapes.Path? _spinner;

    /// <summary>İpucu çubuğunda dönen bir gösterge ve durum metni gösterir.</summary>
    private void SetStatusContent(string text)
    {
        HintContent.Children.Clear();
        _spinner ??= new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M7,1 A6,6 0 0 1 13,7"),
            Stroke = (Brush)FindResource("AccentBrush"),
            StrokeThickness = 2,
            Width = 14,
            Height = 14,
            Margin = new Thickness(0, 0, 9, 0),
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(),
        };
        HintContent.Children.Add(_spinner);
        HintContent.Children.Add(new TextBlock
        {
            Text = text,
            Margin = new Thickness(0, 0, 10, 0),
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        HintContent.Children.Add(new Border
        {
            Style = (Style)FindResource("KeycapStyle"),
            Child = new TextBlock
            {
                Text = "Esc",
                FontFamily = (FontFamily)FindResource("MonoFont"),
                FontSize = 11,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
            },
        });
        HintContent.Children.Add(new TextBlock
        {
            Text = "iptal",
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        _spinner.RenderTransform.BeginAnimation(RotateTransform.AngleProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(800))
            {
                RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
            });
    }

    private void StopSpinner() => _spinner?.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, null);

    private void ShowStatus(string text)
    {
        SetStatusContent(text);
        HintPanel.Visibility = Visibility.Visible;
        if (_capture is null)
        {
            return;
        }

        var anchor = _selection ?? _capture.LocalBounds;
        var monitor = _capture.MonitorFor(anchor);
        ApplyChromeScale(HintPanel, monitor.Scale);
        HintPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = HintPanel.DesiredSize;
        var pos = PlacementHelper.Clamp(
            new Point(anchor.CenterX - size.Width / 2, anchor.CenterY - size.Height / 2), size, monitor.Bounds.ToRect());
        System.Windows.Controls.Canvas.SetLeft(HintPanel, Math.Round(pos.X));
        System.Windows.Controls.Canvas.SetTop(HintPanel, Math.Round(pos.Y));
    }

    private void HideStatus()
    {
        StopSpinner();
        HintPanel.Visibility = _selection is null ? Visibility.Visible : Visibility.Collapsed;
        UpdateHint(CursorInCanvas(), force: true);
    }

    /// <summary>Monitör ölçeğine göre yüzen öğeleri DIP boyutunda gösterir.</summary>
    private static void ApplyChromeScale(FrameworkElement element, double scale)
    {
        if (element.LayoutTransform is ScaleTransform st && Math.Abs(st.ScaleX - scale) < 0.001)
        {
            return;
        }

        element.LayoutTransform = new ScaleTransform(scale, scale);
    }
}
