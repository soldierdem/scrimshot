using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Scrimshot.Linux.Platform;
using Scrimshot.Linux.Tests;
using Scrimshot.Linux.UI;
using AppSettings = Scrimshot.Models.AppSettings;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace Scrimshot.Linux.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });
}

internal sealed class FakeHost : IOverlayHost
{
    public AppSettings Settings { get; } = new AppSettings().Normalize(Path.GetTempPath());

    public Bitmap? Copied { get; private set; }

    public bool Closed { get; private set; }

    public Task<bool> CopyImageAsync(Bitmap image, TopLevel topLevel)
    {
        Copied = image;
        return Task.FromResult(true);
    }

    public Task<bool> SaveImageAsync(Bitmap image, Window owner) => Task.FromResult(true);

    public void Pin(Bitmap image, PixelPoint position)
    {
    }

    public Task<bool> RecognizeTextAsync(ScreenImage image, TopLevel topLevel) => Task.FromResult(false);

    public Task<bool> SearchImageAsync(ScreenImage image) => Task.FromResult(false);

    public Task<bool> SearchTextAsync(ScreenImage image) => Task.FromResult(false);

    public Task CopyColorAsync(string text, TopLevel topLevel) => Task.CompletedTask;

    public void SessionClosed(CaptureSession session) => Closed = true;
}

public class OverlayUiTests
{
    private static readonly string OutDir = Environment.GetEnvironmentVariable("SCRIMSHOT_TEST_OUT")
        ?? Path.Combine(Path.GetTempPath(), "scrimshot-ui");

    private static (CaptureSession Session, OverlayWindow Window, FakeHost Host) Open(int w = 1280, int h = 720)
    {
        OverlayWindow.UseFullScreen = false;
        var host = new FakeHost();
        var session = new CaptureSession(TestImages.Gradient(w, h), [new ScreenInfo(new PixelRect(0, 0, w, h), 1)], host);
        session.Show();
        Dispatcher.UIThread.RunJobs();
        return (session, session.Windows.Single(), host);
    }

    private static void Snapshot(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        Directory.CreateDirectory(OutDir);
        frame?.Save(Path.Combine(OutDir, name + ".png"));
    }

    [AvaloniaFact]
    public void Shows_hint_before_selection()
    {
        var (session, window, _) = Open();
        Assert.Null(window.Selection);
        Snapshot(window, "overlay-hint");
        session.Close();
    }

    [AvaloniaFact]
    public void Drag_creates_selection_and_copy_closes()
    {
        var (session, window, host) = Open();
        window.MouseDown(new Point(200, 150), MouseButton.Left);
        window.MouseMove(new Point(500, 300));
        window.MouseMove(new Point(700, 420));
        window.MouseUp(new Point(700, 420), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Rect(200, 150, 500, 270), window.Selection);
        Snapshot(window, "overlay-selection");

        window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, "c");
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(host.Copied);
        Assert.Equal(new PixelSize(500, 270), host.Copied!.PixelSize);
        Assert.True(host.Closed);
    }

    [AvaloniaFact]
    public void Draws_annotations_and_composes_at_pixel_size()
    {
        var (session, window, _) = Open();
        window.SetSelection(new Rect(120, 90, 640, 400));

        // Dikdörtgen aracı (R) ile sürükleyerek çiz
        window.KeyPress(Key.R, RawInputModifiers.None, PhysicalKey.R, "r");
        window.MouseDown(new Point(160, 130), MouseButton.Left);
        window.MouseMove(new Point(400, 260));
        window.MouseUp(new Point(400, 260), MouseButton.Left);

        // Ok aracı (A)
        window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        window.MouseDown(new Point(600, 420), MouseButton.Left);
        window.MouseMove(new Point(460, 300));
        window.MouseUp(new Point(460, 300), MouseButton.Left);

        // Adım numaraları (N) ve pikselleştirme (X)
        window.KeyPress(Key.N, RawInputModifiers.None, PhysicalKey.N, "n");
        window.MouseDown(new Point(180, 400), MouseButton.Left);
        window.MouseUp(new Point(180, 400), MouseButton.Left);
        window.MouseDown(new Point(230, 400), MouseButton.Left);
        window.MouseUp(new Point(230, 400), MouseButton.Left);
        window.KeyPress(Key.X, RawInputModifiers.None, PhysicalKey.X, "x");
        window.MouseDown(new Point(520, 120), MouseButton.Left);
        window.MouseMove(new Point(740, 220));
        window.MouseUp(new Point(740, 220), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(5, window.Annotations.Count);
        Assert.IsType<RegionEffectAnnotation>(window.Annotations[^1]);
        Assert.NotNull(((RegionEffectAnnotation)window.Annotations[^1]).Image);
        Snapshot(window, "overlay-annotated");

        using var composed = window.ComposeBitmap();
        Assert.Equal(new PixelSize(640, 400), composed!.PixelSize);
        Directory.CreateDirectory(OutDir);
        composed.Save(Path.Combine(OutDir, "composed.png"));

        // Geri al / yinele
        window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
        Assert.Equal(4, window.Annotations.Count);
        window.KeyPress(Key.Y, RawInputModifiers.Control, PhysicalKey.Y, "y");
        Assert.Equal(5, window.Annotations.Count);
        session.Close();
    }

    [AvaloniaFact]
    public void Raw_compose_matches_source_pixels()
    {
        var (session, window, _) = Open();
        window.SetSelection(new Rect(10, 20, 30, 40));
        var image = window.ComposeImage(composed: true)!;
        Assert.Equal((30, 40), (image.Width, image.Height));
        Assert.Equal(session.Image.GetPixel(10, 20), image.GetPixel(0, 0));
        Assert.Equal(session.Image.GetPixel(39, 59), image.GetPixel(29, 39));
        session.Close();
    }

    [AvaloniaFact]
    public void Escape_closes_session()
    {
        var (session, window, host) = Open();
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.True(host.Closed);
        Assert.True(session.IsClosed);
    }

    [AvaloniaFact]
    public void Renders_settings_window()
    {
        var window = new SettingsWindow(new AppSettings().Normalize("/home/user/Pictures/Scrimshot"), (_, _) => true);
        window.Show();
        Snapshot(window, "settings");
        window.Close();
    }
}
