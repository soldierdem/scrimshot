using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Scrimshot.Core.Native;
using Scrimshot.Models;

namespace Scrimshot.Services;

/// <summary>GDI BitBlt ile tüm sanal masaüstünü tek seferde, fiziksel çözünürlükte yakalar.</summary>
public static class ScreenCaptureService
{
    public static CapturedScreen CaptureVirtualScreen()
    {
        var monitors = ScreenService.GetMonitors();
        var bounds = ScreenService.GetVirtualBounds(monitors);
        var image = CaptureRegion(bounds);
        return new CapturedScreen(image, bounds, monitors);
    }

    /// <summary>Ekranın fiziksel koordinatlarda verilen bölgesini Bgr32 olarak yakalar.</summary>
    public static BitmapSource CaptureRegion(PixelRect region)
    {
        IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero, hBitmap = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            screenDc = NativeMethods.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Ekran DC'si alınamadı.");
            }

            memDc = NativeMethods.CreateCompatibleDC(screenDc);
            var header = new NativeMethods.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
                biWidth = region.Width,
                biHeight = -region.Height, // negatif = üstten alta satırlar
                biPlanes = 1,
                biBitCount = 32,
                biCompression = NativeMethods.BI_RGB,
            };

            hBitmap = NativeMethods.CreateDIBSection(screenDc, ref header, NativeMethods.DIB_RGB_COLORS, out var bits, IntPtr.Zero, 0);
            if (hBitmap == IntPtr.Zero || bits == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Yakalama bitmap'i oluşturulamadı.");
            }

            old = NativeMethods.SelectObject(memDc, hBitmap);
            if (!NativeMethods.BitBlt(memDc, 0, 0, region.Width, region.Height, screenDc, region.X, region.Y,
                    NativeMethods.SRCCOPY | NativeMethods.CAPTUREBLT))
            {
                var err = Marshal.GetLastWin32Error();
                var hint = err == 5
                    ? " Antivirüs ekran görüntüsü koruması veya korumalı bir pencere engelliyor olabilir."
                    : string.Empty;
                throw new Win32Exception(err, $"Ekran kopyalanamadı (BitBlt, hata {err}).{hint}");
            }

            NativeMethods.GdiFlush();

            var stride = region.Width * 4;
            var image = BitmapSource.Create(region.Width, region.Height, 96, 96, PixelFormats.Bgr32, null,
                bits, stride * region.Height, stride);
            image.Freeze();
            return image;
        }
        finally
        {
            if (old != IntPtr.Zero)
            {
                NativeMethods.SelectObject(memDc, old);
            }

            if (hBitmap != IntPtr.Zero)
            {
                NativeMethods.DeleteObject(hBitmap);
            }

            if (memDc != IntPtr.Zero)
            {
                NativeMethods.DeleteDC(memDc);
            }

            if (screenDc != IntPtr.Zero)
            {
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }
}
