using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace Scrimshot.Linux.Platform;

/// <summary>Opak BGRA (4 bayt/piksel, satır adımı = genişlik × 4) ham görüntü.</summary>
public sealed class ScreenImage
{
    public ScreenImage(int width, int height, byte[] bgra)
    {
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4)
        {
            throw new ArgumentException("Geçersiz görüntü boyutu.");
        }

        Width = width;
        Height = height;
        Bgra = bgra;
    }

    public int Width { get; }

    public int Height { get; }

    public byte[] Bgra { get; }

    /// <summary>Bölgenin piksellerinin kopyası (bölge görüntü içine kırpılır).</summary>
    public byte[] CopyRegion(int x, int y, int w, int h)
    {
        var result = new byte[w * h * 4];
        for (var row = 0; row < h; row++)
        {
            Buffer.BlockCopy(Bgra, ((y + row) * Width + x) * 4, result, row * w * 4, w * 4);
        }

        return result;
    }

    public (byte R, byte G, byte B) GetPixel(int x, int y)
    {
        x = Math.Clamp(x, 0, Width - 1);
        y = Math.Clamp(y, 0, Height - 1);
        var i = (y * Width + x) * 4;
        return (Bgra[i + 2], Bgra[i + 1], Bgra[i]);
    }

    /// <summary>Avalonia'da gösterilebilir bitmap üretir.</summary>
    public WriteableBitmap ToBitmap() => ToBitmap(Bgra, Width, Height);

    public static WriteableBitmap ToBitmap(byte[] bgra, int width, int height)
    {
        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var fb = bitmap.Lock();
        for (var row = 0; row < height; row++)
        {
            Marshal.Copy(bgra, row * width * 4, fb.Address + row * fb.RowBytes, width * 4);
        }

        return bitmap;
    }

    /// <summary>PNG/JPG/BMP dosyasını çözer.</summary>
    public static ScreenImage Load(string path)
    {
        using var decoded = SKBitmap.Decode(path) ?? throw new InvalidDataException($"Görüntü çözülemedi: {Path.GetFileName(path)}");
        return FromSkia(decoded);
    }

    public static ScreenImage Decode(byte[] encoded)
    {
        using var decoded = SKBitmap.Decode(encoded) ?? throw new InvalidDataException("Görüntü çözülemedi.");
        return FromSkia(decoded);
    }

    /// <summary>BGRA tamponunu PNG veya JPG olarak kodlar.</summary>
    public static byte[] Encode(byte[] bgra, int width, int height, SKEncodedImageFormat format, int quality = 100)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        var handle = GCHandle.Alloc(bgra, GCHandleType.Pinned);
        try
        {
            using var image = SKImage.FromPixels(info, handle.AddrOfPinnedObject(), width * 4);
            using var data = image.Encode(format, quality);
            return data.ToArray();
        }
        finally
        {
            handle.Free();
        }
    }

    public byte[] EncodePng() => Encode(Bgra, Width, Height, SKEncodedImageFormat.Png);

    /// <summary>En uzun kenar <paramref name="maxDimension"/> olacak şekilde küçültür (gerekmiyorsa kendisini döndürür).</summary>
    public ScreenImage Downscale(int maxDimension)
    {
        var scale = Math.Min(1.0, (double)maxDimension / Math.Max(Width, Height));
        return scale >= 1.0 ? this : Resize((int)Math.Round(Width * scale), (int)Math.Round(Height * scale));
    }

    public ScreenImage Resize(int width, int height)
    {
        var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        var handle = GCHandle.Alloc(Bgra, GCHandleType.Pinned);
        try
        {
            using var source = new SKBitmap();
            source.InstallPixels(info, handle.AddrOfPinnedObject(), Width * 4);
            using var resized = source.Resize(new SKImageInfo(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Opaque), SKFilterQuality.High)
                                ?? throw new InvalidOperationException("Görüntü yeniden boyutlandırılamadı.");
            return FromSkia(resized);
        }
        finally
        {
            handle.Free();
        }
    }

    private static ScreenImage FromSkia(SKBitmap bitmap)
    {
        SKBitmap? converted = null;
        try
        {
            var source = bitmap;
            if (bitmap.ColorType != SKColorType.Bgra8888)
            {
                converted = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                if (!bitmap.CopyTo(converted, SKColorType.Bgra8888))
                {
                    using var canvas = new SKCanvas(converted);
                    canvas.Clear(SKColors.Black);
                    canvas.DrawBitmap(bitmap, 0, 0);
                }

                source = converted;
            }

            var w = source.Width;
            var h = source.Height;
            var pixels = new byte[w * h * 4];
            var span = source.GetPixelSpan();
            var rowBytes = source.RowBytes;
            for (var row = 0; row < h; row++)
            {
                span.Slice(row * rowBytes, w * 4).CopyTo(pixels.AsSpan(row * w * 4));
            }

            for (var i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 255;
            }

            return new ScreenImage(w, h, pixels);
        }
        finally
        {
            converted?.Dispose();
        }
    }
}
