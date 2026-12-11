using System.Windows;
using System.Windows.Threading;
using Scrimshot.Core;

namespace Scrimshot;

public partial class App : Application
{
    private SingleInstanceGuard? _instanceGuard;
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log.FilePath = AppPaths.LogFile;

        _instanceGuard = new SingleInstanceGuard();
        if (!_instanceGuard.IsFirstInstance)
        {
            // Zaten çalışan örneğe "yakalama başlat" sinyali gönder ve çık.
            _instanceGuard.SignalFirstInstance();
            _instanceGuard.Dispose();
            _instanceGuard = null;
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("İşlenmeyen hata (AppDomain)", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Gözlemlenmeyen görev hatası", args.Exception);
            args.SetObserved();
        };

        LegacyMigration.Run();
        _controller = new AppController();
        _instanceGuard.ActivationRequested += () => Dispatcher.BeginInvoke(() => _controller?.StartCapture());
        _controller.Start(e.Args.Contains(AutoStart.AutoStartArgument, StringComparer.OrdinalIgnoreCase));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        _instanceGuard?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("İşlenmeyen hata (UI)", e.Exception);
        MessageBox.Show(
            $"Beklenmeyen bir hata oluştu:\n\n{e.Exception.Message}\n\nAyrıntılar günlük dosyasına yazıldı:\n{AppPaths.LogFile}",
            "Scrimshot", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
