using Avalonia;
using Avalonia.Media;
using Scrimshot.Core;
using Scrimshot.Linux.Platform;
using Scrimshot.Linux.UI;

namespace Scrimshot.Linux;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var options = CommandLineOptions.Parse(args);
        if (options.Error is not null)
        {
            Console.Error.WriteLine(options.Error);
            Console.Error.WriteLine("Yardım için: scrimshot --help");
            return 2;
        }

        if (options.ShowHelp)
        {
            Console.WriteLine(CommandLineOptions.HelpText);
            return 0;
        }

        if (options.ShowVersion)
        {
            Console.WriteLine($"Scrimshot {AppIcon.Version}");
            return 0;
        }

        Log.FilePath = LinuxPaths.LogFile;
        Log.EchoToStderr = options.Verbose;

        if (options.SelfTestOutput is not null)
        {
            return SelfTestCapture(options.SelfTestOutput);
        }

        if (options.ImagePath is not null)
        {
            ScreenCapture.OverrideImagePath = Path.GetFullPath(options.ImagePath);
        }

        SingleInstance? instance;
        try
        {
            instance = SingleInstance.TryAcquire();
        }
        catch (Exception ex)
        {
            Log.Error("Tek örnek denetimi başarısız; yine de başlatılıyor", ex);
            return Run(options, null, args);
        }

        if (instance is null)
        {
            // Zaten çalışıyor: komutu ilet (seçeneksiz ikinci çalıştırma yakalama başlatır).
            return options.Autostart || SingleInstance.Send(options.Command) ? 0 : 1;
        }

        if (options.Command == "quit")
        {
            instance.Dispose();
            return 0;
        }

        using (instance)
        {
            return Run(options, instance, args);
        }
    }

    private static int Run(CommandLineOptions options, SingleInstance? instance, string[] args)
    {
        App.Options = options;
        App.Instance = instance;
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
        }
        catch (Exception ex)
        {
            Log.Error("Uygulama başlatılamadı", ex);
            Console.Error.WriteLine($"Scrimshot başlatılamadı: {ex.Message}");
            return 1;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" })
            .With(new X11PlatformOptions { EnableIme = false })
            .LogToTrace();

    /// <summary>Arayüzsüz yakalama denetimi (CI'da Xvfb altında X11 yolunu doğrular).</summary>
    private static int SelfTestCapture(string output)
    {
        try
        {
            var image = ScreenCapture.CaptureAsync().GetAwaiter().GetResult();
            File.WriteAllBytes(output, image.EncodePng());
            Console.WriteLine($"{image.Width}x{image.Height} → {output}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Yakalama başarısız: {ex.Message}");
            return 1;
        }
    }
}
