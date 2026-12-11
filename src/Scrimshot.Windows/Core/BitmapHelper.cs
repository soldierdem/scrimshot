using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Scrimshot.Models;

namespace Scrimshot.Core;

/// <summary>Bitmap kırpma, dönüştürme, kodlama ve piksel işleme yardımcıları.</summary>
public static class BitmapHelper
{
    /// <summary>Kaynağın verilen bölgesinin bağımsız (kaynağa referans tutmayan) Bgr32 kopyası.</summary>
    public static BitmapSource Crop(BitmapSource source, PixelRect rect)
    {
        var bytes = ReadPixels(source, rect);
        return FromPixels(rect.Width, rect.Height, bytes, PixelFormats.Bgr32);
    }

    /// <summary>4 bayt/piksel (Bgr32/Bgra32/Pbgra32) bir kaynağın bölgesini okur. Satır adımı = genişlik × 4.</summary>
    public static byte[] ReadPixels(BitmapSource source, PixelRect rect)
    {
        var src = source.Format.BitsPerPixel == 32 ? source : new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
        var stride = rect.Width * 4;
        var buffer = new byte[stride * rect.Height];
        src.CopyPixels(new Int32Rect(rect.X, rect.Y, rect.Width, rect.Height), buffer, stride, 0);
        return buffer;
    }

    public static BitmapSource FromPixels(int width, int height, byte[] pixels, PixelFormat format)
    {
        var stride = (width * format.BitsPerPixel + 7) / 8;
        var bmp = BitmapSource.Create(width, height, 96, 96, format, null, pixels, stride);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Alfa kanalı belirsizliği olmayan 24 bit kopyaya dönüştürür (pano/kayıt için).</summary>
    public static BitmapSource ToBgr24(BitmapSource source)
    {
        if (source.Format == PixelFormats.Bgr24 && source.IsFrozen)
        {
            return source;
        }

        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0);
        var stride = (source.PixelWidth * 3 + 3) & ~3;
        var buffer = new byte[stride * source.PixelHeight];
        converted.CopyPixels(buffer, stride, 0);
        var bmp = BitmapSource.Create(source.PixelWidth, source.PixelHeight, 96, 96, PixelFormats.Bgr24, null, buffer, stride);
        bmp.Freeze();
        return bmp;
    }

    public static byte[] EncodePng(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder { Interlace = PngInterlaceOption.Off };
        encoder.Frames.Add(BitmapFrame.Create(ToBgr24(source)));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    public static byte[] EncodeJpeg(BitmapSource source, int quality)
    {
        var encoder = new JpegBitmapEncoder { QualityLevel = Math.Clamp(quality, 1, 100) };
        encoder.Frames.Add(BitmapFrame.Create(ToBgr24(source)));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    public static byte[] Encode(BitmapSource source, ImageFormatKind format, int jpegQuality) =>
        format == ImageFormatKind.Jpg ? EncodeJpeg(source, jpegQuality) : EncodePng(source);

    /// <summary>
    /// Panoya konacak CF_DIB verisi: BITMAPINFOHEADER + 24 bit, alttan-üste satırlar.
    /// 24 bit kullanmak, alfa kanalını yanlış yorumlayan uygulamalarda şeffaflık sorununu önler.
    /// </summary>
    public static MemoryStream CreateDibStream(BitmapSource source)
    {
        var bmp = ToBgr24(source);
        int w = bmp.PixelWidth, h = bmp.PixelHeight;
        var stride = (w * 3 + 3) & ~3;
        var pixels = new byte[stride * h];
        bmp.CopyPixels(pixels, stride, 0);

        var ms = new MemoryStream(40 + pixels.Length);
        using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            bw.Write(40);            // biSize
            bw.Write(w);             // biWidth
            bw.Write(h);             // biHeight (pozitif = alttan üste)
            bw.Write((short)1);      // biPlanes
            bw.Write((short)24);     // biBitCount
            bw.Write(0);             // biCompression = BI_RGB
            bw.Write(pixels.Length); // biSizeImage
            bw.Write(3780);          // biXPelsPerMeter (96 DPI)
            bw.Write(3780);          // biYPelsPerMeter
            bw.Write(0);             // biClrUsed
            bw.Write(0);             // biClrImportant
            for (var y = h - 1; y >= 0; y--)
            {
                bw.Write(pixels, y * stride, stride);
            }
        }

        ms.Position = 0;
        return ms;
    }

    /// <summary>Tek bir pikselin rengini okur.</summary>
    public static Color GetPixel(BitmapSource source, int x, int y)
    {
        x = Math.Clamp(x, 0, source.PixelWidth - 1);
        y = Math.Clamp(y, 0, source.PixelHeight - 1);
        var px = new byte[4];
        source.CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0);
        return Color.FromRgb(px[2], px[1], px[0]);
    }

    /// <summary>
    /// Kaynağın (left, top) konumundan width×height boyutundaki bölgeyi 4 bayt/piksel (Bgr32) hedef tampona kopyalar.
    /// Görüntü sınırları dışına taşan pikseller verilen dolgu rengiyle doldurulur (büyütecin kenarlarda kaymasını önler).
    /// </summary>
    public static void CopyPaddedRegion(BitmapSource source, int left, int top, int width, int height, byte[] destination, Color fill)
    {
        var stride = width * 4;
        for (var i = 0; i < stride * height; i += 4)
        {
            destination[i] = fill.B;
            destination[i + 1] = fill.G;
            destination[i + 2] = fill.R;
            destination[i + 3] = 255;
        }

        var srcX = Math.Max(0, left);
        var srcY = Math.Max(0, top);
        var srcRight = Math.Min(source.PixelWidth, left + width);
        var srcBottom = Math.Min(source.PixelHeight, top + height);
        var copyW = srcRight - srcX;
        var copyH = srcBottom - srcY;
        if (copyW <= 0 || copyH <= 0)
        {
            return;
        }

        var src = source.Format.BitsPerPixel == 32 ? source : new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
        var dstX = srcX - left;
        var dstY = srcY - top;
        var offset = dstY * stride + dstX * 4;
        src.CopyPixels(new Int32Rect(srcX, srcY, copyW, copyH), destination, stride, offset);
    }

    /// <summary>Bölgeyi blok boyutunda pikselleştirilmiş, bölge boyutunda bir bitmap olarak döndürür.</summary>
    public static BitmapSource Pixelate(BitmapSource source, PixelRect rect, int block)
    {
        var px = ReadPixels(source, rect);
        Imaging.PixelOps.Pixelate(px, rect.Width, rect.Height, block);
        return FromPixels(rect.Width, rect.Height, px, PixelFormats.Bgr32);
    }

    /// <summary>Bölgeye 3 geçişli kutu bulanıklığı (Gauss yaklaşımı) uygular.</summary>
    public static BitmapSource Blur(BitmapSource source, PixelRect rect, int radius)
    {
        var px = ReadPixels(source, rect);
        Imaging.PixelOps.Blur(px, rect.Width, rect.Height, radius);
        return FromPixels(rect.Width, rect.Height, px, PixelFormats.Bgr32);
    }
    /// <summary>En-boy oranını koruyarak küçük önizleme üretir.</summary>
    public static BitmapSource CreateThumbnail(BitmapSource source, int maxWidth, int maxHeight)
    {
        var scale = Math.Min(1.0, Math.Min((double)maxWidth / source.PixelWidth, (double)maxHeight / source.PixelHeight));
        BitmapSource result = source;
        if (scale < 1.0)
        {
            var tb = new TransformedBitmap(source, new ScaleTransform(scale, scale));
            result = ToBgr24(tb);
        }

        if (!result.IsFrozen)
        {
            result.Freeze();
        }

        return result;
    }
}
