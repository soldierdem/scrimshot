using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Scrimshot.Core.Native;

namespace Scrimshot.UI;

/// <summary>Bildirim alanı ikonunun koyu temalı sağ tık menüsü.</summary>
public sealed class TrayMenu
{
    private readonly ContextMenu _menu = new() { Placement = PlacementMode.MousePoint, StaysOpen = false };
    private readonly MenuItem _captureItem;
    private readonly MenuItem _closePinsItem;

    public TrayMenu(Action capture, Action colorPicker, Action history, Action closePins, Action settings, Action exit)
    {
        _captureItem = Item("Ekran Yakala", Icons.Camera, capture);
        _closePinsItem = Item("Tüm Pinleri Kapat", Icons.Pin, closePins);

        _menu.Items.Add(_captureItem);
        _menu.Items.Add(Item("Renk Seçici", Icons.Picker, colorPicker));
        _menu.Items.Add(Item("Geçmiş", Icons.History, history));
        _menu.Items.Add(_closePinsItem);
        _menu.Items.Add(new Separator());
        _menu.Items.Add(Item("Ayarlar", Icons.Settings, settings));
        _menu.Items.Add(Item("Çıkış", Icons.Exit, exit));

        _menu.Opened += (_, _) =>
        {
            // Menü dışına tıklanınca kapanabilmesi için menü penceresini öne getir.
            if (PresentationSource.FromVisual(_menu) is HwndSource source)
            {
                NativeMethods.SetForegroundWindow(source.Handle);
            }

            _menu.Focus();
            Keyboard.Focus(_captureItem);
        };
    }

    public void Show(string captureGesture, int pinCount)
    {
        _captureItem.InputGestureText = captureGesture;
        _closePinsItem.Visibility = pinCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        _closePinsItem.InputGestureText = pinCount > 0 ? pinCount.ToString() : string.Empty;
        _menu.IsOpen = false;
        _menu.IsOpen = true;
    }

    private static MenuItem Item(string header, string icon, Action action)
    {
        var item = new MenuItem { Header = header, Icon = Icons.Create(icon, 16) };
        item.Click += (_, _) => action();
        return item;
    }
}
