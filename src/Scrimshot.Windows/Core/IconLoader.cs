using System.Windows;
using System.Windows.Media.Imaging;
using Scrimshot.Core.Native;

namespace Scrimshot.Core;

/// <summary>Gömülü Scrimshot.ico dosyasından istenen boyutta Win32 HICON veya WPF görüntüsü üretir.</summary>
public static class IconLoader
{
    private static readonly Uri IconUri = new("pack://application:,,,/Assets/Scrimshot.ico", UriKind.Absolute);

    /// <summary>İstenen boyuta en uygun ikon girdisinden HICON oluşturur. Çağıran DestroyIcon ile serbest bırakmalıdır.</summary>
    public static IntPtr CreateIconHandle(int size)
    {
        try
        {
            var data = ReadIconFile();
            var (offset, length) = FindBestEntry(data, size);
            var entry = new byte[length];
            Buffer.BlockCopy(data, offset, entry, 0, length);
            var hIcon = NativeMethods.CreateIconFromResourceEx(entry, (uint)length, true, 0x00030000, size, size, 0);
            if (hIcon != IntPtr.Zero)
            {
                return hIcon;
            }

            Log.Warn("CreateIconFromResourceEx başarısız, sistem ikonu kullanılıyor.");
        }
        catch (Exception ex)
        {
            Log.Warn("Uygulama ikonu yüklenemedi", ex);
        }

        return NativeMethods.LoadIcon(IntPtr.Zero, new IntPtr(NativeMethods.IDI_APPLICATION));
    }

    /// <summary>WPF pencereleri için ikon kaynağı.</summary>
    public static BitmapFrame? CreateWindowIcon()
    {
        try
        {
            var info = Application.GetResourceStream(IconUri);
            if (info is null)
            {
                return null;
            }

            using var stream = info.Stream;
            var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            return decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
        }
        catch (Exception ex)
        {
            Log.Warn("Pencere ikonu yüklenemedi", ex);
            return null;
        }
    }

    private static byte[] ReadIconFile()
    {
        var info = Application.GetResourceStream(IconUri) ?? throw new InvalidOperationException("İkon kaynağı bulunamadı.");
        using var stream = info.Stream;
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>ICO dizinini okuyup istenen boyuta eşit/büyük en küçük girdiyi seçer.</summary>
    private static (int Offset, int Length) FindBestEntry(byte[] ico, int size)
    {
        var count = BitConverter.ToUInt16(ico, 4);
        (int Offset, int Length, int Size)? best = null;
        (int Offset, int Length, int Size)? largest = null;

        for (var i = 0; i < count; i++)
        {
            var e = 6 + i * 16;
            var dim = ico[e] == 0 ? 256 : ico[e];
            var length = (int)BitConverter.ToUInt32(ico, e + 8);
            var offset = (int)BitConverter.ToUInt32(ico, e + 12);
            var candidate = (offset, length, dim);

            if (dim >= size && (best is null || dim < best.Value.Size))
            {
                best = candidate;
            }

            if (largest is null || dim > largest.Value.Size)
            {
                largest = candidate;
            }
        }

        var chosen = best ?? largest ?? throw new InvalidDataException("Geçersiz ikon dosyası.");
        return (chosen.Offset, chosen.Length);
    }
}
