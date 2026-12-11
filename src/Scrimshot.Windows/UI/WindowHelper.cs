using System.Windows;
using System.Windows.Interop;
using Scrimshot.Core.Native;
using Scrimshot.Models;

namespace Scrimshot.UI;

/// <summary>Pencereleri fiziksel piksel koordinatlarıyla konumlandırma ve DWM yardımcıları.</summary>
public static class WindowHelper
{
    public static IntPtr EnsureHandle(Window window) => new WindowInteropHelper(window).EnsureHandle();

    /// <summary>Windows 10 20H1+ / 11'de koyu başlık çubuğu ve yuvarlatılmış köşeler.</summary>
    public static void ApplyDarkTitleBar(Window window)
    {
        var hwnd = EnsureHandle(window);
        var dark = 1;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        var round = 2; // DWMWCP_ROUND
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
    }

    /// <summary>Pencereyi fiziksel koordinatlarda konumlandırır ve boyutlandırır.</summary>
    public static void SetBounds(IntPtr hwnd, PixelRect rect, bool topmost)
    {
        var flags = NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER;
        if (!topmost)
        {
            flags |= NativeMethods.SWP_NOZORDER;
        }

        NativeMethods.SetWindowPos(hwnd, topmost ? NativeMethods.HWND_TOPMOST : IntPtr.Zero,
            rect.X, rect.Y, rect.Width, rect.Height, flags);
    }

    /// <summary>Boyutu değiştirmeden fiziksel konuma taşır (önce hedef monitörün DPI'ına geçmek için).</summary>
    public static void MoveTo(IntPtr hwnd, int x, int y)
    {
        NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }

    public static PixelRect GetBounds(IntPtr hwnd)
    {
        NativeMethods.GetWindowRect(hwnd, out var r);
        return new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    /// <summary>DWM gizleme: pencere çizilir ama ekranda gösterilmez (ilk karede titremeyi önler).</summary>
    public static void SetCloak(IntPtr hwnd, bool cloak)
    {
        var value = cloak ? 1 : 0;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAK, ref value, sizeof(int));
    }

    /// <summary>Pencereyi odak çalmayan (ve isteğe bağlı fare tıklamalarını geçiren) hale getirir.</summary>
    public static void MakeNoActivate(IntPtr hwnd, bool clickThrough)
    {
        var ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        ex |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
        if (clickThrough)
        {
            ex |= NativeMethods.WS_EX_TRANSPARENT;
        }

        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
    }

    public static void ForceForeground(Window window)
    {
        var hwnd = EnsureHandle(window);
        window.Activate();
        if (NativeMethods.GetForegroundWindow() != hwnd)
        {
            NativeMethods.SetForegroundWindow(hwnd);
        }

        window.Focus();
    }
}
