using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Scrimshot.Linux.UI;

/// <summary>Pin penceresinin istediği eylemler.</summary>
public interface IPinHost
{
    Task<bool> CopyImageAsync(Bitmap image, TopLevel topLevel);

    Task<bool> SaveImageAsync(Bitmap image, Window owner);

    Task<bool> SearchImageAsync(Bitmap image);

    void PinClosed(PinWindow window);
}

/// <summary>
/// Ekrana sabitlenmiş görüntü: her zaman üstte, sürükleyerek taşınır, tekerlekle yakınlaştırılır,
/// Ctrl+tekerlek ile saydamlaşır, çift tık veya Esc ile kapanır.
/// </summary>
public sealed class PinWindow : Window
{
    private readonly Bitmap _bitmap;
    private readonly IPinHost _host;
    private readonly Image _image;
    private readonly Border _frame;
    private readonly Border _hud;
    private readonly TextBlock _hudText;
    private readonly DispatcherTimer _hudTimer;
    private double _zoom = 1;

    public PinWindow(Bitmap bitmap, PixelPoint position, IPinHost host)
    {
        _bitmap = bitmap;
        _host = host;

        Title = "Scrimshot · Sabitlenmiş";
        SystemDecorations = SystemDecorations.None;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = position;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];

        _image = new Image { Source = bitmap, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapInterpolationMode(_image, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        _hudText = Forge.Mono(string.Empty, 11, Forge.TextBrush);
        _hud = new Border
        {
            Background = Forge.PanelBrush,
            BorderBrush = Forge.PanelBorderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(6),
            Child = _hudText,
            IsVisible = false,
            IsHitTestVisible = false,
        };
        var grid = new Grid();
        grid.Children.Add(_image);
        grid.Children.Add(_hud);
        _frame = new Border { BorderThickness = new Thickness(1), BorderBrush = Forge.PanelBorderBrush, Child = grid };
        Content = _frame;

        _hudTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(1200), DispatcherPriority.Normal, (_, _) =>
        {
            _hud.IsVisible = false;
            _hudTimer?.Stop();
        });

        Activated += (_, _) => _frame.BorderBrush = Forge.AccentBrush;
        Deactivated += (_, _) => _frame.BorderBrush = Forge.PanelBorderBrush;
        Opened += (_, _) => ApplyZoom();
        ContextMenu = BuildMenu();
    }

    private ContextMenu BuildMenu()
    {
        MenuItem Item(string header, string? gesture, Action action)
        {
            var item = new MenuItem { Header = header, InputGesture = gesture is null ? null : KeyGesture.Parse(gesture) };
            item.Click += (_, _) => action();
            return item;
        }

        return new ContextMenu
        {
            Items =
            {
                Item("Kopyala", "Ctrl+C", Copy),
                Item("Kaydet…", "Ctrl+S", Save),
                Item("Görseli ara · Google Lens", "Ctrl+G", SearchImage),
                new Separator(),
                Item("Gerçek boyut (%100)", "Ctrl+D0", () => SetZoom(1)),
                Item("Saydamlığı sıfırla", null, () => SetOpacity(1)),
                new Separator(),
                Item("Kapat", "Escape", Close),
            },
        };
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            Close();
            return;
        }

        BeginMoveDrag(e);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            SetOpacity(Opacity + (e.Delta.Y > 0 ? 0.1 : -0.1));
        }
        else
        {
            SetZoom(_zoom * (e.Delta.Y > 0 ? 1.1 : 1 / 1.1));
        }

        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                break;
            case Key.C when ctrl:
                Copy();
                break;
            case Key.S when ctrl:
                Save();
                break;
            case Key.G when ctrl:
                SearchImage();
                break;
            case Key.D0 when ctrl:
                SetZoom(1);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _hudTimer.Stop();
        _host.PinClosed(this);
        _bitmap.Dispose();
    }

    private void SetZoom(double zoom)
    {
        _zoom = Math.Clamp(zoom, 0.1, 8);
        ApplyZoom();
        ShowHud($"{Math.Round(_zoom * 100)}%");
    }

    private void ApplyZoom()
    {
        // Görüntü fiziksel pikselde birebir başlar: DIP boyutu = piksel / ekran ölçeği.
        var scaling = RenderScaling > 0 ? RenderScaling : 1;
        _image.Width = Math.Max(16, _bitmap.PixelSize.Width * _zoom / scaling);
        _image.Height = Math.Max(16, _bitmap.PixelSize.Height * _zoom / scaling);
    }

    private void SetOpacity(double value)
    {
        Opacity = Math.Clamp(value, 0.2, 1);
        ShowHud($"saydamlık {Math.Round(Opacity * 100)}%");
    }

    private void ShowHud(string text)
    {
        _hudText.Text = text;
        _hud.IsVisible = true;
        _hudTimer.Stop();
        _hudTimer.Start();
    }

    private async void Copy()
    {
        if (await _host.CopyImageAsync(_bitmap, this))
        {
            ShowHud("kopyalandı");
        }
    }

    private async void Save() => await _host.SaveImageAsync(_bitmap, this);

    private async void SearchImage()
    {
        ShowHud("Google Lens'e yükleniyor…");
        await _host.SearchImageAsync(_bitmap);
    }
}
