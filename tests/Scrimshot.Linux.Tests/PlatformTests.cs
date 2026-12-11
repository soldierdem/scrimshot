using Avalonia;
using Avalonia.Input;
using Scrimshot.Linux;
using Scrimshot.Linux.Platform;
using Scrimshot.Linux.UI;
using SkiaSharp;

namespace Scrimshot.Linux.Tests;

public class HotkeyTests
{
    [Theory]
    [InlineData("PrintScreen", HotkeyModifiers.None, "PrintScreen", 0xFF61u)]
    [InlineData("Ctrl+Alt+Shift+S", HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift, "S", 0x73u)]
    [InlineData("win+f12", HotkeyModifiers.Super, "F12", 0xFFC9u)]
    [InlineData("Ctrl + 5", HotkeyModifiers.Control, "5", 0x35u)]
    public void Parses_windows_compatible_gestures(string text, HotkeyModifiers mods, string key, uint keysym)
    {
        Assert.True(LinuxHotkey.TryParse(text, out var h));
        Assert.Equal(mods, h.Modifiers);
        Assert.Equal(key, h.Key);
        Assert.Equal(keysym, h.Keysym);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+Bilinmeyen")]
    [InlineData("A+B")]
    public void Rejects_invalid_gestures(string text) => Assert.False(LinuxHotkey.TryParse(text, out _));

    [Fact]
    public void Round_trips_canonical_text() =>
        Assert.Equal("Ctrl+Alt+Shift+S", LinuxHotkey.TryParse("shift+ctrl+alt+s", out var h) ? h.ToString() : null);

    [Fact]
    public void Builds_gesture_from_avalonia_keys()
    {
        Assert.Equal("PrintScreen", LinuxHotkey.FromAvalonia(Key.PrintScreen, KeyModifiers.None));
        Assert.Equal("Ctrl+Shift+S", LinuxHotkey.FromAvalonia(Key.S, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Equal("Win+F9", LinuxHotkey.FromAvalonia(Key.F9, KeyModifiers.Meta));
        Assert.Null(LinuxHotkey.FromAvalonia(Key.S, KeyModifiers.None)); // tek harf genel kısayol olamaz
        Assert.Null(LinuxHotkey.FromAvalonia(Key.LeftShift, KeyModifiers.Shift));
    }
}

public class X11ConversionTests
{
    [Fact]
    public void Converts_32bpp_bgrx_with_row_padding()
    {
        // 2×2, satır adımı 12 bayt (4 bayt dolgu)
        byte[] data =
        [
            1, 2, 3, 0, 4, 5, 6, 0, 99, 99, 99, 99,
            7, 8, 9, 0, 10, 11, 12, 0, 99, 99, 99, 99,
        ];
        var layout = new X11Capture.PixelLayout(32, 12, true, 0xFF0000, 0xFF00, 0xFF);
        var bgra = X11Capture.ConvertToBgra(data, 2, 2, layout);
        Assert.Equal(new byte[] { 1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255 }, bgra);
    }

    [Fact]
    public void Converts_16bpp_rgb565()
    {
        // saf kırmızı (0xF800) ve saf mavi (0x001F), küçük endian
        byte[] data = [0x00, 0xF8, 0x1F, 0x00];
        var layout = new X11Capture.PixelLayout(16, 4, true, 0xF800, 0x07E0, 0x001F);
        var bgra = X11Capture.ConvertToBgra(data, 2, 1, layout);
        Assert.Equal(new byte[] { 0, 0, 255, 255, 255, 0, 0, 255 }, bgra);
    }

    [Fact]
    public void Converts_32bpp_big_endian_rgb()
    {
        byte[] data = [0x00, 0x11, 0x22, 0x33];
        var layout = new X11Capture.PixelLayout(32, 4, false, 0xFF0000, 0xFF00, 0xFF);
        Assert.Equal(new byte[] { 0x33, 0x22, 0x11, 255 }, X11Capture.ConvertToBgra(data, 1, 1, layout));
    }
}

public class OcrTests
{
    [Fact]
    public void Parses_tesseract_language_list()
    {
        const string output = "List of available languages in \"/usr/share/tesseract-ocr/5/tessdata/\" (4):\neng\nosd\ntur\nchi_sim\n";
        Assert.Equal(new[] { "eng", "tur", "chi_sim" }, TesseractOcr.ParseLanguageList(output));
    }

    [Theory]
    [InlineData("auto", new[] { "eng", "tur" }, "tur+eng")]
    [InlineData("auto", new[] { "eng" }, "eng")]
    [InlineData("tr", new[] { "eng" }, null)]
    [InlineData("en", new[] { "eng", "tur" }, "eng")]
    [InlineData("auto", new string[0], null)]
    public void Picks_language(string setting, string[] installed, string? expected) =>
        Assert.Equal(expected, TesseractOcr.PickLanguage(setting, installed));

    [Fact]
    public void Cleans_tesseract_output() =>
        Assert.Equal("Merhaba dünya\n\nikinci", TesseractOcr.CleanUp("Merhaba dünya  \r\n\n\n\nikinci\n\f"));
}

public class CommandLineTests
{
    [Fact]
    public void Parses_options()
    {
        var o = CommandLineOptions.Parse(["--capture", "--image", "x.png", "-v"]);
        Assert.Equal("capture", o.Command);
        Assert.Equal("x.png", o.ImagePath);
        Assert.True(o.Verbose);
        Assert.Null(o.Error);
    }

    [Fact]
    public void Defaults_to_open_and_reports_unknown() =>
        Assert.Equal(("open", "Bilinmeyen seçenek: --foo"), (CommandLineOptions.Parse([]).Command, CommandLineOptions.Parse(["--foo"]).Error));
}

public class ScreenMappingTests
{
    [Fact]
    public void Maps_two_monitors_side_by_side()
    {
        var screens = new[] { new ScreenInfo(new PixelRect(0, 0, 1920, 1080), 1), new ScreenInfo(new PixelRect(1920, 0, 2560, 1440), 1.25) };
        var map = CaptureSession.MapScreens(screens, 4480, 1440);
        Assert.Equal(new PixelRect(0, 0, 1920, 1080), map[0].Region);
        Assert.Equal(new PixelRect(1920, 0, 2560, 1440), map[1].Region);
    }

    [Fact]
    public void Scales_regions_when_image_is_logical_size()
    {
        var screens = new[] { new ScreenInfo(new PixelRect(0, 0, 3840, 2160), 2) };
        var map = CaptureSession.MapScreens(screens, 1920, 1080);
        Assert.Equal(new PixelRect(0, 0, 1920, 1080), map.Single().Region);
    }

    [Fact]
    public void Falls_back_to_full_image_without_screens() =>
        Assert.Equal(new PixelRect(0, 0, 800, 600), CaptureSession.MapScreens([], 800, 600).Single().Region);
}

public class MiscPlatformTests
{
    [Fact]
    public void Builds_portal_request_path() =>
        Assert.Equal("/org/freedesktop/portal/desktop/request/1_42/scrimshot7", PortalCapture.RequestPath(":1.42", "scrimshot7"));

    [Fact]
    public void Encodes_and_decodes_images()
    {
        var image = TestImages.Gradient(64, 32);
        var decoded = ScreenImage.Decode(image.EncodePng());
        Assert.Equal((64, 32), (decoded.Width, decoded.Height));
        Assert.Equal(image.Bgra, decoded.Bgra);

        var jpg = ScreenImage.Encode(image.Bgra, 64, 32, SKEncodedImageFormat.Jpeg, 90);
        Assert.Equal(0xFF, jpg[0]);
        Assert.Equal(0xD8, jpg[1]);

        var small = TestImages.Gradient(4000, 1000).Downscale(2000);
        Assert.Equal((2000, 500), (small.Width, small.Height));
    }

    [Fact]
    public void Copies_regions()
    {
        var image = TestImages.Gradient(10, 10);
        var region = image.CopyRegion(2, 3, 4, 2);
        Assert.Equal(4 * 2 * 4, region.Length);
        Assert.Equal(image.GetPixel(2, 3), (region[2], region[1], region[0]));
    }

    [Fact]
    public async Task Single_instance_forwards_commands()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sc-{Guid.NewGuid():N}.sock");
        using var first = SingleInstance.TryAcquire(path);
        Assert.NotNull(first);
        Assert.Null(SingleInstance.TryAcquire(path));

        var received = new TaskCompletionSource<string>();
        first!.CommandReceived += c => received.TrySetResult(c);
        first.StartListening();
        Assert.True(SingleInstance.Send("capture", path));
        var command = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("capture", command);
    }
}

internal static class TestImages
{
    /// <summary>Renk geçişli, üzerinde koyu "pencere" blokları olan yapay masaüstü.</summary>
    public static ScreenImage Gradient(int w, int h)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                var window = x % 400 is > 40 and < 360 && y % 300 is > 40 and < 260;
                px[i] = (byte)(window ? 40 : 120 + x * 100 / w);
                px[i + 1] = (byte)(window ? 38 : 90 + y * 80 / h);
                px[i + 2] = (byte)(window ? 36 : 60);
                px[i + 3] = 255;
            }
        }

        return new ScreenImage(w, h, px);
    }
}
