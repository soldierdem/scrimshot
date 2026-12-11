using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Scrimshot.Core;
using Scrimshot.Models;
using Scrimshot.Services;
using Scrimshot.UI.Annotations;
using Xunit;

namespace Scrimshot.Tests;

public class ImagingTests
{
    /// <summary>Her pikseli (x, y, x^y) renginde olan Bgr32 test görüntüsü.</summary>
    private static BitmapSource Gradient(int w, int h)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                px[i] = (byte)(x ^ y);   // B
                px[i + 1] = (byte)y;     // G
                px[i + 2] = (byte)x;     // R
                px[i + 3] = 255;
            }
        }

        return BitmapHelper.FromPixels(w, h, px, PixelFormats.Bgr32);
    }

    [Fact]
    public void Crop_IsPixelExact() => Sta.Run(() =>
    {
        var crop = BitmapHelper.Crop(Gradient(200, 100), new PixelRect(50, 20, 30, 10));
        Assert.Equal(30, crop.PixelWidth);
        Assert.Equal(10, crop.PixelHeight);
        Assert.Equal(Color.FromRgb(50, 20, 50 ^ 20), BitmapHelper.GetPixel(crop, 0, 0));
        Assert.Equal(Color.FromRgb(79, 29, 79 ^ 29), BitmapHelper.GetPixel(crop, 29, 9));
    });

    [Fact]
    public void CopyPaddedRegion_KeepsTargetPixelCenteredAtEdges() => Sta.Run(() =>
    {
        var src = Gradient(40, 30);
        var fill = Color.FromRgb(0x14, 0x13, 0x12);
        var buf = new byte[15 * 15 * 4];

        // Sol-üst köşe (0, 0): 15×15 büyütecin merkezi (7, 7) kaynak (0, 0) olmalı, (0, 0) dolgu renginde kalmalı.
        BitmapHelper.CopyPaddedRegion(src, -7, -7, 15, 15, buf, fill);
        var center = (7 * 15 + 7) * 4;
        Assert.Equal(Color.FromRgb(0, 0, 0), Color.FromRgb(buf[center + 2], buf[center + 1], buf[center]));
        Assert.Equal(fill, Color.FromRgb(buf[2], buf[1], buf[0]));

        // Sağ-alt köşe (39, 29): merkez (7, 7) kaynak (39, 29), sağ-alt (14, 14) dolgu rengi olmalı.
        BitmapHelper.CopyPaddedRegion(src, 39 - 7, 29 - 7, 15, 15, buf, fill);
        var expected = BitmapHelper.GetPixel(src, 39, 29);
        Assert.Equal(expected, Color.FromRgb(buf[center + 2], buf[center + 1], buf[center]));
        var br = (14 * 15 + 14) * 4;
        Assert.Equal(fill, Color.FromRgb(buf[br + 2], buf[br + 1], buf[br]));
    });

    [Fact]
    public void Pixelate_FillsBlocksWithAverage() => Sta.Run(() =>
    {
        var result = BitmapHelper.Pixelate(Gradient(64, 64), new PixelRect(0, 0, 8, 8), 4);
        var a = BitmapHelper.GetPixel(result, 0, 0);
        var b = BitmapHelper.GetPixel(result, 3, 3);
        Assert.Equal(a, b);
        Assert.Equal(1, a.R); // (0+1+2+3)/4 = 1
        Assert.NotEqual(a, BitmapHelper.GetPixel(result, 4, 0));
    });

    [Fact]
    public void Blur_PreservesSizeAndSmooths() => Sta.Run(() =>
    {
        var px = new byte[20 * 20 * 4];
        var center = (10 * 20 + 10) * 4;
        px[center] = px[center + 1] = px[center + 2] = 255;
        var src = BitmapHelper.FromPixels(20, 20, px, PixelFormats.Bgr32);
        var blurred = BitmapHelper.Blur(src, new PixelRect(0, 0, 20, 20), 2);
        Assert.Equal(20, blurred.PixelWidth);
        Assert.True(BitmapHelper.GetPixel(blurred, 10, 10).R < 255);
        Assert.True(BitmapHelper.GetPixel(blurred, 11, 10).R > 0);
    });

    [Fact]
    public void Dib_HasBottomUpHeaderAndCorrectSize() => Sta.Run(() =>
    {
        using var dib = BitmapHelper.CreateDibStream(Gradient(5, 3));
        var bytes = dib.ToArray();
        Assert.Equal(40, BitConverter.ToInt32(bytes, 0));
        Assert.Equal(5, BitConverter.ToInt32(bytes, 4));
        Assert.Equal(3, BitConverter.ToInt32(bytes, 8));      // pozitif = alttan üste
        Assert.Equal(24, BitConverter.ToInt16(bytes, 14));
        var stride = (5 * 3 + 3) & ~3;
        Assert.Equal(40 + stride * 3, bytes.Length);
        // İlk satır görüntünün EN ALT satırı olmalı (y = 2): G kanalı = 2
        Assert.Equal(2, bytes[40 + 1]);
    });

    [Fact]
    public void Png_RoundTripsDimensions() => Sta.Run(() =>
    {
        var png = BitmapHelper.EncodePng(Gradient(123, 45));
        var decoder = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.Equal(123, decoder.Frames[0].PixelWidth);
        Assert.Equal(45, decoder.Frames[0].PixelHeight);
        Assert.Equal(Color.FromRgb(100, 10, 100 ^ 10), BitmapHelper.GetPixel(decoder.Frames[0], 100, 10));
    });

    [Fact]
    public void Jpeg_EncodesWithQuality() => Sta.Run(() =>
    {
        var low = BitmapHelper.EncodeJpeg(Gradient(200, 200), 20);
        var high = BitmapHelper.EncodeJpeg(Gradient(200, 200), 100);
        Assert.True(high.Length > low.Length);
    });

    [Fact]
    public void Renderer_WithoutAnnotations_ReturnsExactCrop() => Sta.Run(() =>
    {
        var screen = Gradient(300, 200);
        var result = AnnotationRenderer.Render(screen, new PixelRect(10, 20, 100, 50), []);
        Assert.Equal(100, result.PixelWidth);
        Assert.Equal(Color.FromRgb(10, 20, 10 ^ 20), BitmapHelper.GetPixel(result, 0, 0));
    });

    [Fact]
    public void Renderer_DrawsAnnotationsInSelectionSpaceAtFullResolution() => Sta.Run(() =>
    {
        var screen = BitmapHelper.FromPixels(400, 300, new byte[400 * 300 * 4], PixelFormats.Bgr32);
        var selection = new PixelRect(100, 100, 200, 100);
        var red = Color.FromRgb(255, 0, 0);
        var rect = new RectangleAnnotation(red, 4, new Point(150, 120)) { Rect = new Rect(150, 120, 60, 40) };
        var step = new StepAnnotation(Color.FromRgb(0, 0, 255), 12, new Point(250, 170), 1);

        var result = AnnotationRenderer.Render(screen, selection, [rect, step]);

        Assert.Equal(200, result.PixelWidth);
        Assert.Equal(100, result.PixelHeight);
        Assert.Equal(red, BitmapHelper.GetPixel(result, 50, 30));         // dikdörtgenin sol kenarı (150-100, 140-100)
        Assert.Equal(Colors.Black, BitmapHelper.GetPixel(result, 80, 40)); // dikdörtgenin içi boş
        Assert.True(BitmapHelper.GetPixel(result, 150 - 8, 70).B > 200);  // adım dairesi (rakamın yanı)
    });

    [Fact]
    public void History_UndoRedoAndStepNumbers()
    {
        Sta.Run(() =>
        {
            var history = new AnnotationHistory();
            history.Add(new StepAnnotation(Colors.Red, 10, new Point(0, 0), history.NextStepNumber()));
            history.Add(new StepAnnotation(Colors.Red, 10, new Point(0, 0), history.NextStepNumber()));
            Assert.Equal(3, history.NextStepNumber());
            Assert.True(history.Undo());
            Assert.Equal(2, history.NextStepNumber());
            Assert.True(history.CanRedo);
            Assert.True(history.Redo());
            Assert.Equal(2, history.Items.Count);
            history.Undo();
            history.Add(new LineAnnotation(Colors.Red, 2, new Point(0, 0), arrow: true));
            Assert.False(history.CanRedo); // yeni nesne yineleme yığınını temizler
        });
    }

    [Fact]
    public void ScreenCapture_CoversAllMonitorsAtPhysicalResolution() => Sta.Run(() =>
    {
        var capture = ScreenCaptureService.CaptureVirtualScreen();
        Assert.Equal(capture.VirtualBounds.Width, capture.Image.PixelWidth);
        Assert.Equal(capture.VirtualBounds.Height, capture.Image.PixelHeight);
        Assert.NotEmpty(capture.Monitors);
        Assert.All(capture.Monitors, m => Assert.True(capture.LocalBounds.Intersect(m.Bounds) == m.Bounds));
        Assert.Contains(capture.Monitors, m => m.IsPrimary);
    });

    [Fact]
    public async Task Ocr_ReadsRenderedText()
    {
        var langs = OcrService.AvailableLanguageTags;
        if (!langs.Any(l => l.StartsWith("tr", StringComparison.OrdinalIgnoreCase) || l.StartsWith("en", StringComparison.OrdinalIgnoreCase)))
        {
            return; // Bu makinede TR/EN OCR paketi yok; servis bu durumda uyarı döndürür (aşağıdaki test).
        }

        BitmapSource? image = null;
        Sta.Run(() =>
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 640, 120));
                var ft = TextAnnotation.Format("Scrimshot OCR 2026", 44, Brushes.Black);
                dc.DrawText(ft, new Point(20, 30));
            }

            var rtb = new RenderTargetBitmap(640, 120, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            image = rtb;
        });

        var outcome = await OcrService.RecognizeAsync(image!, "auto");
        Assert.True(outcome.Success, outcome.Error);
        Assert.Contains("Scrimshot", outcome.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("2026", outcome.Text);
    }
}
