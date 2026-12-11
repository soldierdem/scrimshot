namespace Scrimshot.Imaging;

/// <summary>
/// 4 bayt/piksel (BGRA veya RGBA; alfa kanalı 4. bayt) ham tamponlar üzerinde çalışan, arayüz çatısından
/// bağımsız görüntü efektleri. Satır adımı = genişlik × 4. Sonuçta alfa her zaman 255 olur.
/// </summary>
public static class PixelOps
{
    /// <summary>Tamponu yerinde, verilen blok boyutunda pikselleştirir.</summary>
    public static void Pixelate(byte[] px, int w, int h, int block)
    {
        block = Math.Max(2, block);
        var stride = w * 4;
        for (var by = 0; by < h; by += block)
        {
            var bh = Math.Min(block, h - by);
            for (var bx = 0; bx < w; bx += block)
            {
                var bw = Math.Min(block, w - bx);
                long c0 = 0, c1 = 0, c2 = 0;
                for (var y = by; y < by + bh; y++)
                {
                    var i = y * stride + bx * 4;
                    for (var x = 0; x < bw; x++, i += 4)
                    {
                        c0 += px[i];
                        c1 += px[i + 1];
                        c2 += px[i + 2];
                    }
                }

                var n = bw * bh;
                byte a0 = (byte)(c0 / n), a1 = (byte)(c1 / n), a2 = (byte)(c2 / n);
                for (var y = by; y < by + bh; y++)
                {
                    var i = y * stride + bx * 4;
                    for (var x = 0; x < bw; x++, i += 4)
                    {
                        px[i] = a0;
                        px[i + 1] = a1;
                        px[i + 2] = a2;
                        px[i + 3] = 255;
                    }
                }
            }
        }
    }

    /// <summary>Tamponu yerinde 3 geçişli kutu bulanıklığıyla (Gauss yaklaşımı) bulanıklaştırır.</summary>
    public static void Blur(byte[] px, int w, int h, int radius)
    {
        radius = Math.Max(1, radius);
        var tmp = new byte[px.Length];
        for (var pass = 0; pass < 3; pass++)
        {
            BoxBlurHorizontal(px, tmp, w, h, radius);
            BoxBlurVertical(tmp, px, w, h, radius);
        }
    }

    private static void BoxBlurHorizontal(byte[] src, byte[] dst, int w, int h, int r)
    {
        var stride = w * 4;
        var size = 2 * r + 1;
        for (var y = 0; y < h; y++)
        {
            var row = y * stride;
            for (var c = 0; c < 3; c++)
            {
                var sum = 0;
                for (var i = -r; i <= r; i++)
                {
                    sum += src[row + Math.Clamp(i, 0, w - 1) * 4 + c];
                }

                for (var x = 0; x < w; x++)
                {
                    dst[row + x * 4 + c] = (byte)(sum / size);
                    var add = Math.Min(x + r + 1, w - 1);
                    var rem = Math.Max(x - r, 0);
                    sum += src[row + add * 4 + c] - src[row + rem * 4 + c];
                }
            }

            for (var x = 0; x < w; x++)
            {
                dst[row + x * 4 + 3] = 255;
            }
        }
    }

    private static void BoxBlurVertical(byte[] src, byte[] dst, int w, int h, int r)
    {
        var stride = w * 4;
        var size = 2 * r + 1;
        for (var x = 0; x < w; x++)
        {
            var col = x * 4;
            for (var c = 0; c < 3; c++)
            {
                var sum = 0;
                for (var i = -r; i <= r; i++)
                {
                    sum += src[Math.Clamp(i, 0, h - 1) * stride + col + c];
                }

                for (var y = 0; y < h; y++)
                {
                    dst[y * stride + col + c] = (byte)(sum / size);
                    var add = Math.Min(y + r + 1, h - 1);
                    var rem = Math.Max(y - r, 0);
                    sum += src[add * stride + col + c] - src[rem * stride + col + c];
                }
            }

            for (var y = 0; y < h; y++)
            {
                dst[y * stride + col + 3] = 255;
            }
        }
    }
}
