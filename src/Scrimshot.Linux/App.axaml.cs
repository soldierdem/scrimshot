using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Scrimshot.Linux.Platform;

namespace Scrimshot.Linux;

public partial class App : Application
{
    private AppController? _controller;

    /// <summary>Program.Main tarafından atanır.</summary>
    public static CommandLineOptions Options { get; set; } = new();

    public static SingleInstance? Instance { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
            _controller = new AppController(desktop);
            desktop.Exit += (_, _) => _controller.Dispose();
            _controller.Start(Options, Instance);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
