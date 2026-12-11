using System.Numerics;
using System.Runtime.InteropServices;

namespace Scrimshot.Linux.Platform;

/// <summary>X11 kök penceresinin (tüm monitörler) görüntüsünü XGetImage ile alır.</summary>
public static class X11Capture
{
    private const string LibX11 = "libX11.so.6";
    private const int ZPixmap = 2;
    private const int LsbFirst = 0;

    public static ScreenImage CaptureRoot()
    {
        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero)
        {
            throw new InvalidOperationException("X sunucusuna bağlanılamadı (DISPLAY).");
        }

        try
        {
            var root = XDefaultRootWindow(display);
            if (XGetGeometry(display, root, out _, out _, out _, out var width, out var height, out _, out _) == 0 || width == 0 || height == 0)
            {
                throw new InvalidOperationException("Kök pencere boyutu okunamadı.");
            }

            var imagePtr = XGetImage(display, root, 0, 0, width, height, nuint.MaxValue, ZPixmap);
            if (imagePtr == IntPtr.Zero)
            {
                throw new InvalidOperationException("XGetImage başarısız oldu.");
            }

            try
            {
                var image = Marshal.PtrToStructure<XImage>(imagePtr);
                var format = new PixelLayout(image.bits_per_pixel, image.bytes_per_line, image.byte_order == LsbFirst,
                    (uint)image.red_mask, (uint)image.green_mask, (uint)image.blue_mask);
                var length = image.bytes_per_line * image.height;
                var data = new byte[length];
                Marshal.Copy(image.data, data, 0, length);
                return new ScreenImage(image.width, image.height, ConvertToBgra(data, image.width, image.height, format));
            }
            finally
            {
                XDestroyImage(imagePtr);
            }
        }
        finally
        {
            XCloseDisplay(display);
        }
    }

    /// <summary>XImage piksel düzeni.</summary>
    public readonly record struct PixelLayout(int BitsPerPixel, int BytesPerLine, bool LittleEndian, uint RedMask, uint GreenMask, uint BlueMask);

    /// <summary>XImage verisini opak BGRA'ya dönüştürür (24/32 bpp hızlı yol, 16 bpp ve diğer maskeler genel yol).</summary>
    public static byte[] ConvertToBgra(byte[] data, int width, int height, PixelLayout f)
    {
        var result = new byte[width * height * 4];
        var bytesPerPixel = f.BitsPerPixel / 8;
        if (f.BitsPerPixel is not (16 or 24 or 32))
        {
            throw new NotSupportedException($"{f.BitsPerPixel} bit/piksel desteklenmiyor.");
        }

        var fast = f.BitsPerPixel == 32 && f.LittleEndian && f.RedMask == 0xFF0000 && f.GreenMask == 0xFF00 && f.BlueMask == 0xFF;
        for (var y = 0; y < height; y++)
        {
            var src = y * f.BytesPerLine;
            var dst = y * width * 4;
            if (fast)
            {
                Buffer.BlockCopy(data, src, result, dst, width * 4);
                for (var x = 3; x < width * 4; x += 4)
                {
                    result[dst + x] = 255;
                }

                continue;
            }

            for (var x = 0; x < width; x++, src += bytesPerPixel, dst += 4)
            {
                uint p = 0;
                for (var b = 0; b < bytesPerPixel; b++)
                {
                    var value = (uint)data[src + b];
                    p |= f.LittleEndian ? value << (8 * b) : value << (8 * (bytesPerPixel - 1 - b));
                }

                result[dst] = Channel(p, f.BlueMask);
                result[dst + 1] = Channel(p, f.GreenMask);
                result[dst + 2] = Channel(p, f.RedMask);
                result[dst + 3] = 255;
            }
        }

        return result;
    }

    private static byte Channel(uint pixel, uint mask)
    {
        if (mask == 0)
        {
            return 0;
        }

        var shift = BitOperations.TrailingZeroCount(mask);
        var bits = BitOperations.PopCount(mask);
        var value = (pixel & mask) >> shift;
        var max = (1u << bits) - 1;
        return (byte)(value * 255 / max);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XImage
    {
        public int width;
        public int height;
        public int xoffset;
        public int format;
        public IntPtr data;
        public int byte_order;
        public int bitmap_unit;
        public int bitmap_bit_order;
        public int bitmap_pad;
        public int depth;
        public int bytes_per_line;
        public int bits_per_pixel;
        public nuint red_mask;
        public nuint green_mask;
        public nuint blue_mask;
    }

    [DllImport(LibX11)]
    private static extern IntPtr XOpenDisplay(IntPtr name);

    [DllImport(LibX11)]
    private static extern int XCloseDisplay(IntPtr display);

    [DllImport(LibX11)]
    private static extern nuint XDefaultRootWindow(IntPtr display);

    [DllImport(LibX11)]
    private static extern int XGetGeometry(IntPtr display, nuint drawable, out nuint root, out int x, out int y,
        out uint width, out uint height, out uint border, out uint depth);

    [DllImport(LibX11)]
    private static extern IntPtr XGetImage(IntPtr display, nuint drawable, int x, int y, uint width, uint height, nuint planeMask, int format);

    [DllImport(LibX11)]
    private static extern int XDestroyImage(IntPtr image);
}
