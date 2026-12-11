using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Scrimshot.Core;
using Scrimshot.Services;

namespace Scrimshot.UI;

/// <summary>Odak çalmayan, tıklamaları geçiren, kendiliğinden kaybolan küçük bildirim penceresi.</summary>
public sealed class ToastWindow : Window
{
    private readonly DispatcherTimer _timer;
    private bool _dismissing;

    public ToastWindow(string title, string? message, NotificationKind kind, int durationMs)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000;
        Top = -32000;
        Opacity = 0;
        Title = "Scrimshot";
        UseLayoutRounding = true;
        Content = BuildContent(title, message, kind);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(durationMs) };
        _timer.Tick += (_, _) => Dismiss(immediate: false);
    }

    public void ShowToast()
    {
        var monitor = ScreenService.GetMonitorAt(ScreenService.GetCursorPosition());
        var work = monitor.WorkArea;
        var hwnd = WindowHelper.EnsureHandle(this);
        WindowHelper.MakeNoActivate(hwnd, clickThrough: true);

        // Önce hedef monitöre taşı ki WPF o monitörün DPI'ıyla ölçeklesin.
        WindowHelper.MoveTo(hwnd, work.X + work.Width / 2, work.Y + work.Height / 2);
        Show();

        Dispatcher.BeginInvoke(() =>
        {
            var bounds = WindowHelper.GetBounds(hwnd);
            var gap = (int)Math.Round(12 * monitor.Scale);
            var x = work.Right - bounds.Width - gap;
            var y = work.Bottom - bounds.Height - gap;
            WindowHelper.SetBounds(hwnd, new Models.PixelRect(x, y, bounds.Width, bounds.Height), topmost: true);
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
            _timer.Start();
        }, DispatcherPriority.Loaded);
    }

    public void Dismiss(bool immediate)
    {
        if (_dismissing)
        {
            return;
        }

        _dismissing = true;
        _timer.Stop();
        if (immediate)
        {
            Close();
            return;
        }

        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }

    private static UIElement BuildContent(string title, string? message, NotificationKind kind)
    {
        // Düz panel + solda türüne göre renkli şerit; sağ üstte saat. Yumuşak gölge yok, sert ofset gölge var.
        var resources = Application.Current.Resources;
        var stripe = kind switch
        {
            NotificationKind.Warning => (Brush)resources["WarningBrush"],
            NotificationKind.Error => (Brush)resources["DangerBrush"],
            NotificationKind.Info => (Brush)resources["TextSecondaryBrush"],
            _ => (Brush)resources["AccentBrush"],
        };
        var ui = (FontFamily)resources["UiFont"];

        var header = new DockPanel { LastChildFill = true };
        var clock = new TextBlock
        {
            Text = DateTime.Now.ToString("HH:mm"),
            FontFamily = (FontFamily)resources["MonoFont"],
            FontSize = 10.5,
            Foreground = (Brush)resources["TextDisabledBrush"],
            Margin = new Thickness(14, 1, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        DockPanel.SetDock(clock, Dock.Right);
        header.Children.Add(clock);
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)resources["TextPrimaryBrush"],
            FontFamily = ui,
            TextWrapping = TextWrapping.Wrap,
        });

        var texts = new StackPanel { MaxWidth = 340 };
        texts.Children.Add(header);
        if (!string.IsNullOrWhiteSpace(message))
        {
            texts.Children.Add(new TextBlock
            {
                Text = message,
                FontSize = 12,
                Margin = new Thickness(0, 3, 0, 0),
                Foreground = (Brush)resources["TextSecondaryBrush"],
                FontFamily = ui,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 120,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
        }

        var body = new DockPanel();
        var bar = new Border { Width = 3, Background = stripe };
        DockPanel.SetDock(bar, Dock.Left);
        body.Children.Add(bar);
        body.Children.Add(new Border { Padding = new Thickness(12, 9, 14, 10), Child = texts });

        var root = new Grid { Margin = new Thickness(0, 0, 4, 4), MinWidth = 240 };
        root.Children.Add(new Border
        {
            Margin = new Thickness(4, 4, -4, -4),
            Background = new SolidColorBrush(Color.FromArgb(0x8C, 0, 0, 0)),
            CornerRadius = new CornerRadius(3),
        });
        root.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(3),
            Background = (Brush)resources["SurfaceBrush"],
            BorderBrush = (Brush)resources["BorderStrongBrush"],
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = body,
        });
        return root;
    }
}
