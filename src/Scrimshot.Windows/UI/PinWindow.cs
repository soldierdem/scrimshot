using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Scrimshot.Core;
using Scrimshot.Models;
using Scrimshot.Services;

namespace Scrimshot.UI;

/// <summary>
/// Görüntüyü ekrana sabitleyen çerçevesiz, her zaman üstte pencere.
/// Sürükle: taşı • Tekerlek: yakınlaştır • Ctrl+Tekerlek: opaklık • Çift tık / Esc: kapat • Sağ tık: menü.
/// </summary>
public sealed class PinWindow : Window
{
    /// <summary>Gölge için ayrılan saydam kenar (DIP).</summary>
    private const double ShadowMargin = 10;
    private const double MinZoom = 0.1;
    private const double MaxZoom = 8.0;

    private readonly BitmapSource _image;
    private readonly IImageActions _actions;
    private readonly Image _imageControl;
    private readonly Border _hud;
    private readonly TextBlock _hudText;
    private readonly DispatcherTimer _hudTimer;
    private readonly Border _frame;
    private IntPtr _hwnd;
    private CancellationTokenSource? _busyCts;
    private bool _closed;

    public PinWindow(BitmapSource image, IImageActions actions)
    {
        _image = image;
        _actions = actions;

        Title = "Scrimshot Pin";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000;
        Top = -32000;
        Width = 100;
        Height = 100;
        UseLayoutRounding = true;
        Cursor = Cursors.SizeAll;
        Icon = IconLoader.CreateWindowIcon();

        _imageControl = new Image { Source = image, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(_imageControl, BitmapScalingMode.NearestNeighbor);

        _hudText = new TextBlock
        {
            Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
            FontFamily = (FontFamily)Application.Current.Resources["MonoFont"],
            FontSize = 11.5,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        _hud = new Border
        {
            Style = (Style)Application.Current.Resources["OverlayChipStyle"],
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(8),
            Child = _hudText,
            Opacity = 0,
        };

        var root = new Grid();
        // Sert ofset gölge (sağ-alt), görüntü ve odakta turuncuya dönen ince çerçeve.
        root.Children.Add(new Border
        {
            Margin = new Thickness(ShadowMargin + 5, ShadowMargin + 5, ShadowMargin - 5, ShadowMargin - 5),
            Background = new SolidColorBrush(Color.FromArgb(0x73, 0, 0, 0)),
        });
        root.Children.Add(new Border { Margin = new Thickness(ShadowMargin), Child = _imageControl });
        _frame = new Border
        {
            Margin = new Thickness(ShadowMargin - 1),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)Application.Current.Resources["BorderStrongBrush"],
            IsHitTestVisible = false,
        };
        root.Children.Add(_frame);
        Activated += (_, _) => _frame.BorderBrush = (Brush)Application.Current.Resources["AccentBrush"];
        Deactivated += (_, _) => _frame.BorderBrush = (Brush)Application.Current.Resources["BorderStrongBrush"];
        root.Children.Add(_hud);
        Content = root;

        _hudTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
        _hudTimer.Tick += (_, _) =>
        {
            _hudTimer.Stop();
            _hud.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)));
        };

        ContextMenu = BuildContextMenu();
        Closed += (_, _) =>
        {
            _closed = true;
            _hudTimer.Stop();
            _busyCts?.Cancel();
            _busyCts?.Dispose();
            _busyCts = null;
        };
    }

    /// <summary>Pencereyi, görüntü fiziksel ekran konumuna 1:1 piksel denk gelecek şekilde açar.</summary>
    public void ShowAt(PixelRect screenRect)
    {
        _hwnd = WindowHelper.EnsureHandle(this);
        WindowHelper.MoveTo(_hwnd, screenRect.X, screenRect.Y);
        Show();
        ApplyRect(screenRect.X, screenRect.Y, _image.PixelWidth, _image.PixelHeight);
        Activate();
        var dipW = _image.PixelWidth / Math.Max(0.5, DeviceScale);
        var hint = dipW >= 260
            ? "sürükle taşı · tekerlek zoom · ctrl+tekerlek opaklık · çift tık kapat"
            : dipW >= 140
                ? "sürükle · zoom · çift tık kapat"
                : null;
        if (hint is not null)
        {
            ShowHud(hint, 2600, dipW);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2)
        {
            Close();
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // Fare bırakılmışken DragMove çağrılırsa yok say.
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            ChangeOpacity(e.Delta > 0 ? 0.1 : -0.1);
        }
        else
        {
            Zoom(e.Delta > 0 ? 1.1 : 1 / 1.1, ScreenService.GetCursorPosition());
        }

        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        switch (key)
        {
            case Key.Escape:
                Close();
                break;
            case Key.C when ctrl:
                _actions.CopyImage(_image, addToHistory: false);
                break;
            case Key.S when ctrl:
                _actions.SaveImage(_image, addToHistory: false, owner: this);
                break;
            case Key.T when ctrl:
                RunAsyncAction("metin okunuyor…", ct => _actions.CopyTextFromImageAsync(_image, ct));
                break;
            case Key.G when ctrl && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift):
                RunAsyncAction("metin aranıyor…", ct => _actions.SearchTextOnWebAsync(_image, ct));
                break;
            case Key.G when ctrl:
                SearchImage();
                break;
            case Key.D1 or Key.NumPad1 or Key.D0 or Key.NumPad0:
                ResetZoom();
                break;
            case Key.OemPlus or Key.Add:
                Zoom(1.1, null);
                break;
            case Key.OemMinus or Key.Subtract:
                Zoom(1 / 1.1, null);
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down:
                Nudge(key, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private double DeviceScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private int MarginPx => (int)Math.Round(ShadowMargin * DeviceScale);

    /// <summary>Görüntü alanını (gölge kenarı hariç) fiziksel koordinatlarda ayarlar.</summary>
    private void ApplyRect(double imageX, double imageY, double imageWidth, double imageHeight)
    {
        var m = MarginPx;
        var rect = new PixelRect(
            (int)Math.Round(imageX) - m,
            (int)Math.Round(imageY) - m,
            Math.Max(8, (int)Math.Round(imageWidth)) + 2 * m,
            Math.Max(8, (int)Math.Round(imageHeight)) + 2 * m);
        WindowHelper.SetBounds(_hwnd, rect, topmost: true);

        var zoom = imageWidth / _image.PixelWidth;
        RenderOptions.SetBitmapScalingMode(_imageControl,
            zoom >= 0.999 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
    }

    private void Zoom(double factor, Point? anchor)
    {
        var bounds = WindowHelper.GetBounds(_hwnd);
        var m = MarginPx;
        double imgX = bounds.X + m, imgY = bounds.Y + m;
        double curW = bounds.Width - 2.0 * m, curH = bounds.Height - 2.0 * m;
        var zoom = Math.Clamp(curW / _image.PixelWidth * factor, MinZoom, MaxZoom);
        if (Math.Abs(zoom - 1.0) < 0.04)
        {
            zoom = 1.0; // %100'e yapışma
        }

        var newW = _image.PixelWidth * zoom;
        var newH = _image.PixelHeight * zoom;
        var a = anchor ?? new Point(imgX + curW / 2, imgY + curH / 2);
        var rx = Math.Clamp((a.X - imgX) / curW, 0, 1);
        var ry = Math.Clamp((a.Y - imgY) / curH, 0, 1);
        ApplyRect(a.X - rx * newW, a.Y - ry * newH, newW, newH);
        ShowHud($"%{Math.Round(zoom * 100)}");
    }

    private void ResetZoom()
    {
        var bounds = WindowHelper.GetBounds(_hwnd);
        double cx = bounds.X + bounds.Width / 2.0, cy = bounds.Y + bounds.Height / 2.0;
        ApplyRect(cx - _image.PixelWidth / 2.0, cy - _image.PixelHeight / 2.0, _image.PixelWidth, _image.PixelHeight);
        ShowHud("%100");
    }

    private void ChangeOpacity(double delta) => SetOpacity(Opacity + delta);

    private void SetOpacity(double value)
    {
        Opacity = Math.Clamp(Math.Round(value, 2), 0.2, 1.0);
        ShowHud($"opaklık %{Math.Round(Opacity * 100)}");
    }

    private void Nudge(Key key, int step)
    {
        var b = WindowHelper.GetBounds(_hwnd);
        var (dx, dy) = key switch
        {
            Key.Left => (-step, 0),
            Key.Right => (step, 0),
            Key.Up => (0, -step),
            _ => (0, step),
        };
        WindowHelper.SetBounds(_hwnd, b.Offset(dx, dy), topmost: true);
    }

    private void ShowHud(string text, int durationMs = 1400, double? imageDipWidth = null)
    {
        var dipW = imageDipWidth ?? Math.Max(0, ActualWidth - 2 * ShadowMargin);
        _hudText.Text = text;
        _hud.MaxWidth = Math.Max(48, Math.Min(360, dipW - 16));
        _hud.BeginAnimation(OpacityProperty, null);
        _hud.Opacity = 1;
        _hudTimer.Stop();
        _hudTimer.Interval = TimeSpan.FromMilliseconds(durationMs);
        _hudTimer.Start();
    }

    private void SearchImage() =>
        RunAsyncAction("google lens'e gönderiliyor…", ct => _actions.SearchImageOnWebAsync(_image, ct));

    private async void RunAsyncAction(string status, Func<CancellationToken, Task<bool>> action)
    {
        if (_busyCts is not null || _closed)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _busyCts = cts;
        ShowHud(status, 4000);
        try
        {
            await action(cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Pencere kapatıldıysa iptal sessizce yutulur.
        }
        finally
        {
            if (ReferenceEquals(_busyCts, cts))
            {
                _busyCts = null;
            }

            cts.Dispose();
        }
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(MenuItem("Kopyala", Icons.Copy, "Ctrl+C", () => _actions.CopyImage(_image, addToHistory: false)));
        menu.Items.Add(MenuItem("Kaydet…", Icons.Save, "Ctrl+S", () => _actions.SaveImage(_image, addToHistory: false, owner: this)));
        menu.Items.Add(MenuItem("Metni kopyala (OCR)", Icons.Ocr, "Ctrl+T", () => RunAsyncAction("metin okunuyor…", ct => _actions.CopyTextFromImageAsync(_image, ct))));
        menu.Items.Add(MenuItem("Görseli ara · Google Lens", Icons.ImageSearch, "Ctrl+G", SearchImage));
        menu.Items.Add(MenuItem("Metni web'de ara", Icons.TextSearch, "Ctrl+Shift+G", () => RunAsyncAction("metin aranıyor…", ct => _actions.SearchTextOnWebAsync(_image, ct))));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItem("Gerçek boyut (%100)", Icons.ZoomReset, "1", ResetZoom));
        menu.Items.Add(MenuItem("Opaklık %100", Icons.Opacity, null, () => SetOpacity(1.0)));
        menu.Items.Add(MenuItem("Opaklık %70", Icons.Opacity, null, () => SetOpacity(0.7)));
        menu.Items.Add(MenuItem("Opaklık %40", Icons.Opacity, null, () => SetOpacity(0.4)));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItem("Kapat", Icons.Close, "Esc", Close));
        return menu;
    }

    private static MenuItem MenuItem(string header, string icon, string? gesture, Action action)
    {
        var item = new MenuItem { Header = header, Icon = Icons.Create(icon, 16), InputGestureText = gesture ?? string.Empty };
        item.Click += (_, _) => action();
        return item;
    }
}
