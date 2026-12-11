using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Scrimshot.Core;
using Scrimshot.Linux.Platform;
using Scrimshot.Linux.UI;
using Scrimshot.Services;
using SkiaSharp;
using AppSettings = Scrimshot.Models.AppSettings;
using ImageFormatKind = Scrimshot.Models.ImageFormatKind;

namespace Scrimshot.Linux;

/// <summary>Uygulama yaşam döngüsü: tepsi, kısayollar, yakalama oturumları, pinler ve tüm görüntü eylemleri.</summary>
public sealed class AppController : IOverlayHost, IPinHost, IDisposable
{
    private readonly IClassicDesktopStyleApplicationLifetime _desktop;
    private readonly SettingsService _settings = new(LinuxPaths.SettingsFile, LinuxPaths.DefaultSaveDirectory);
    private readonly List<PinWindow> _pins = new();
    private Window? _probe;
    private TrayIcon? _tray;
    private XcbHotkeys? _hotkeys;
    private SingleInstance? _instance;
    private CaptureSession? _session;
    private SettingsWindow? _settingsWindow;
    private string? _lastSaveDirectory;
    private bool _capturing;
    private bool _hotkeyActive;

    public AppController(IClassicDesktopStyleApplicationLifetime desktop) => _desktop = desktop;

    public AppSettings Settings => _settings.Current;

    public void Start(CommandLineOptions options, SingleInstance? instance)
    {
        _settings.Load();
        _probe = new Window { Width = 1, Height = 1, ShowInTaskbar = false, SystemDecorations = SystemDecorations.None };
        CreateTray();

        _hotkeys = XcbHotkeys.TryCreate();
        if (_hotkeys is not null)
        {
            _hotkeys.Pressed += _ => Dispatcher.UIThread.Post(StartCapture);
            RegisterHotkeys(startup: true);
        }

        _instance = instance;
        if (_instance is not null)
        {
            _instance.CommandReceived += command => Dispatcher.UIThread.Post(() => HandleCommand(command));
            _instance.StartListening();
        }

        Log.Info($"Scrimshot {AppIcon.Version} başlatıldı (oturum: {LinuxPaths.SessionName}, kısayol: {(_hotkeyActive ? "etkin" : "yok")})");

        switch (options.Command)
        {
            case "capture":
                StartCapture();
                break;
            case "settings":
                OpenSettings();
                break;
            default:
                if (!options.Autostart && Settings.ShowStartupNotification)
                {
                    Desktop.Notify("Scrimshot çalışıyor", StartupHint());
                }

                break;
        }
    }

    private string StartupHint()
    {
        if (_hotkeyActive && LinuxHotkey.TryParse(Settings.Hotkeys.Capture, out var main))
        {
            return $"{main} ile ekran görüntüsü alın.";
        }

        return LinuxPaths.IsWayland
            ? "Tepsi simgesine tıklayın ya da masaüstü ayarlarından bir tuşa 'scrimshot --capture' komutunu atayın."
            : "Tepsi simgesine tıklayın ya da Ayarlar'dan bir kısayol seçin.";
    }

    private void HandleCommand(string command)
    {
        switch (command)
        {
            case "settings":
                OpenSettings();
                break;
            case "quit":
                Exit();
                break;
            default:
                StartCapture();
                break;
        }
    }

    // ---------------------------------------------------------------- tepsi ve kısayollar

    private void CreateTray()
    {
        var capture = new NativeMenuItem("Ekran görüntüsü al");
        capture.Click += (_, _) => StartCapture();
        var settings = new NativeMenuItem("Ayarlar…");
        settings.Click += (_, _) => OpenSettings();
        var folder = new NativeMenuItem("Kayıt klasörünü aç");
        folder.Click += (_, _) => Shell.OpenFolder(LinuxPaths.EnsureDirectory(Settings.SaveDirectory));
        var exit = new NativeMenuItem("Çıkış");
        exit.Click += (_, _) => Exit();

        var menu = new NativeMenu();
        menu.Items.Add(capture);
        menu.Items.Add(settings);
        menu.Items.Add(folder);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exit);

        _tray = new TrayIcon { Icon = AppIcon.Window, ToolTipText = "Scrimshot", Menu = menu, IsVisible = true };
        _tray.Clicked += (_, _) => StartCapture();
        TrayIcon.SetIcons(Application.Current!, [_tray]);
    }

    private void RegisterHotkeys(bool startup)
    {
        if (_hotkeys is null)
        {
            return;
        }

        var requested = new List<(string, LinuxHotkey)>();
        if (LinuxHotkey.TryParse(Settings.Hotkeys.Capture, out var main))
        {
            requested.Add(("capture", main));
        }

        if (LinuxHotkey.TryParse(Settings.Hotkeys.CaptureAlternative, out var alt) && alt != main)
        {
            requested.Add(("capture-alt", alt));
        }

        var failed = _hotkeys.SetHotkeys(requested);
        _hotkeyActive = failed.Count < requested.Count;
        if (failed.Count == 0)
        {
            return;
        }

        Log.Warn("Kısayol kaydedilemedi: " + string.Join(", ", failed));
        // Açılışta yalnızca hiçbiri çalışmıyorsa uyar; ayar değişikliğinde her zaman.
        if (!startup || !_hotkeyActive)
        {
            Desktop.Notify("Kısayol kaydedilemedi",
                $"{string.Join(", ", failed)} başka bir uygulama tarafından kullanılıyor. Ayarlardan başka bir kısayol seçin.", error: true);
        }
    }

    // ---------------------------------------------------------------- yakalama

    public async void StartCapture()
    {
        if (_session is not null)
        {
            _session.ActiveWindow?.Activate();
            return;
        }

        if (_capturing)
        {
            return;
        }

        _capturing = true;
        try
        {
            await Task.Delay(120); // tepsi menüsünün ekrandan kalkması için
            var image = await ScreenCapture.CaptureAsync();
            var screens = (_probe?.Screens.All ?? []).Select(s => new ScreenInfo(s.Bounds, s.Scaling)).ToList();
            _session = new CaptureSession(image, screens, this);
            _session.Show();
        }
        catch (CaptureException ex)
        {
            Log.Error("Ekran görüntüsü alınamadı", ex);
            Desktop.Notify("Ekran görüntüsü alınamadı", ex.Message.Split('\n')[0], error: true);
        }
        catch (Exception ex)
        {
            Log.Error("Yakalama başlatılamadı", ex);
            Desktop.Notify("Ekran görüntüsü alınamadı", ex.Message, error: true);
        }
        finally
        {
            _capturing = false;
        }
    }

    public void SessionClosed(CaptureSession session)
    {
        if (_session == session)
        {
            _session = null;
        }
    }

    // ---------------------------------------------------------------- görüntü eylemleri

    public async Task<bool> CopyImageAsync(Bitmap image, TopLevel topLevel)
    {
        var png = EncodePng(image);
        if (await Desktop.SetClipboardImageAsync(png, topLevel ?? _probe))
        {
            NotifyInfo("Panoya kopyalandı", $"{image.PixelSize.Width} × {image.PixelSize.Height}");
            return true;
        }

        Desktop.Notify("Panoya kopyalanamadı",
            LinuxPaths.IsWayland ? "wl-clipboard paketini kurun: sudo apt install wl-clipboard" : "xclip paketini kurun: sudo apt install xclip",
            error: true);
        return false;
    }

    public async Task<bool> SaveImageAsync(Bitmap image, Window owner)
    {
        var s = Settings;
        var ext = s.DefaultFormat == ImageFormatKind.Jpg ? ".jpg" : ".png";
        var directory = _lastSaveDirectory ?? s.SaveDirectory;
        try
        {
            LinuxPaths.EnsureDirectory(directory);
        }
        catch (Exception ex)
        {
            Log.Warn($"Kayıt klasörü oluşturulamadı: {directory}", ex);
            directory = LinuxPaths.EnsureDirectory(LinuxPaths.DefaultSaveDirectory);
        }

        var name = FileNameTemplate.Build(s.FileNameTemplate, image.PixelSize.Width, image.PixelSize.Height, DateTime.Now, directory, ext);
        var png = new FilePickerFileType("PNG görüntüsü") { Patterns = ["*.png"], MimeTypes = ["image/png"] };
        var jpg = new FilePickerFileType("JPG görüntüsü") { Patterns = ["*.jpg", "*.jpeg"], MimeTypes = ["image/jpeg"] };

        IStorageFile? file;
        try
        {
            file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Görüntüyü kaydet",
                SuggestedFileName = name + ext,
                DefaultExtension = ext.TrimStart('.'),
                SuggestedStartLocation = await owner.StorageProvider.TryGetFolderFromPathAsync(directory),
                ShowOverwritePrompt = true,
                FileTypeChoices = ext == ".jpg" ? [jpg, png] : [png, jpg],
            });
        }
        catch (Exception ex)
        {
            // Dosya penceresi açılamadıysa (portal/GTK yok) doğrudan kayıt klasörüne yaz.
            Log.Warn("Kaydet penceresi açılamadı; doğrudan kaydediliyor", ex);
            var direct = Path.Combine(directory, name + ext);
            await File.WriteAllBytesAsync(direct, Encode(image, ext));
            NotifyInfo("Kaydedildi", direct);
            return true;
        }

        if (file is null)
        {
            return false;
        }

        try
        {
            var path = file.TryGetLocalPath();
            var fileExt = Path.GetExtension(path ?? file.Name).ToLowerInvariant();
            if (fileExt is not (".png" or ".jpg" or ".jpeg"))
            {
                fileExt = ext;
                path = path is null ? null : path + ext;
            }

            var bytes = Encode(image, fileExt);
            if (path is not null)
            {
                await File.WriteAllBytesAsync(path, bytes);
                _lastSaveDirectory = Path.GetDirectoryName(path);
            }
            else
            {
                await using var stream = await file.OpenWriteAsync();
                await stream.WriteAsync(bytes);
            }

            NotifyInfo("Kaydedildi", path ?? file.Name);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Görüntü kaydedilemedi", ex);
            Desktop.Notify("Kaydedilemedi", ex.Message, error: true);
            return false;
        }
    }

    public void Pin(Bitmap image, PixelPoint position)
    {
        var pin = new PinWindow(image, position, this);
        _pins.Add(pin);
        pin.Show();
    }

    public void PinClosed(PinWindow window) => _pins.Remove(window);

    public async Task<bool> RecognizeTextAsync(ScreenImage image, TopLevel topLevel)
    {
        var result = await TesseractOcr.RecognizeAsync(image, Settings.OcrLanguage);
        if (result.Status != TesseractOcr.Status.Success)
        {
            NotifyOcrFailure(result, "Metin bulunamadı");
            return false;
        }

        if (!await Desktop.SetClipboardTextAsync(result.Text, topLevel ?? _probe))
        {
            Desktop.Notify("Metin panoya kopyalanamadı", "wl-clipboard veya xclip paketini kurun.", error: true);
            return false;
        }

        var preview = result.Text.Replace('\n', ' ');
        NotifyInfo("Metin kopyalandı", preview.Length > 90 ? preview[..90] + "…" : preview);
        return true;
    }

    public async Task<bool> SearchImageAsync(ScreenImage image)
    {
        try
        {
            var png = image.Downscale(WebSearch.MaxUploadDimension).EncodePng();
            var uri = await WebSearch.UploadToLensAsync(png);
            if (!WebSearch.OpenInBrowser(uri))
            {
                Desktop.Notify("Tarayıcı açılamadı", "xdg-open bulunamadı.", error: true);
                return false;
            }

            NotifyInfo("Google Lens açıldı", "Sonuçlar tarayıcınızda.");
            return true;
        }
        catch (WebSearchException ex)
        {
            Desktop.Notify("Görsel aranamadı", ex.Message, error: true);
            return false;
        }
    }

    public Task<bool> SearchImageAsync(Bitmap image) => SearchImageAsync(ScreenImage.Decode(EncodePng(image)));

    public async Task<bool> SearchTextAsync(ScreenImage image)
    {
        var result = await TesseractOcr.RecognizeAsync(image, Settings.OcrLanguage);
        if (result.Status != TesseractOcr.Status.Success)
        {
            NotifyOcrFailure(result, "Aranacak metin yok");
            return false;
        }

        var engine = Settings.SearchEngine;
        if (WebSearch.BuildTextSearchUri(engine, result.Text) is not { } uri)
        {
            NotifyInfo("Aranacak metin yok", "Seçili alanda okunabilir metin bulunamadı.");
            return false;
        }

        if (!WebSearch.OpenInBrowser(uri))
        {
            Desktop.Notify("Tarayıcı açılamadı", "xdg-open bulunamadı.", error: true);
            return false;
        }

        NotifyInfo($"{SearchEngines.DisplayName(engine)} araması açıldı", WebSearch.NormalizeQuery(result.Text));
        return true;
    }

    public async Task CopyColorAsync(string text, TopLevel topLevel)
    {
        if (await Desktop.SetClipboardTextAsync(text, topLevel ?? _probe))
        {
            NotifyInfo("Renk kopyalandı", text);
        }
        else
        {
            Desktop.Notify("Renk kopyalanamadı", "wl-clipboard veya xclip paketini kurun.", error: true);
        }
    }

    private void NotifyOcrFailure(TesseractOcr.Result result, string noTextTitle)
    {
        switch (result.Status)
        {
            case TesseractOcr.Status.NoText:
                NotifyInfo(noTextTitle, "Seçili alanda okunabilir metin bulunamadı.");
                break;
            case TesseractOcr.Status.NotInstalled:
                Desktop.Notify("Tesseract kurulu değil", "Metin tanıma için: sudo apt install tesseract-ocr tesseract-ocr-tur", error: true);
                break;
            case TesseractOcr.Status.LanguageMissing:
                Desktop.Notify("OCR dil paketi eksik", $"Kurmak için: sudo apt install {result.Detail}", error: true);
                break;
            default:
                Desktop.Notify("Metin tanınamadı", result.Detail ?? "Tesseract hata verdi.", error: true);
                break;
        }
    }

    private void NotifyInfo(string title, string body)
    {
        if (Settings.ShowNotifications)
        {
            Desktop.Notify(title, body);
        }
        else
        {
            Log.Info($"{title}: {body}");
        }
    }

    private byte[] Encode(Bitmap image, string extension)
    {
        var png = EncodePng(image);
        if (extension is not (".jpg" or ".jpeg"))
        {
            return png;
        }

        var decoded = ScreenImage.Decode(png);
        return ScreenImage.Encode(decoded.Bgra, decoded.Width, decoded.Height, SKEncodedImageFormat.Jpeg, Settings.JpegQuality);
    }

    private static byte[] EncodePng(Bitmap image)
    {
        using var stream = new MemoryStream();
        image.Save(stream);
        return stream.ToArray();
    }

    // ---------------------------------------------------------------- ayarlar ve çıkış

    public void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(Settings, (updated, autostart) =>
        {
            if (!_settings.Save(updated))
            {
                Desktop.Notify("Ayarlar kaydedilemedi", _settings.FilePath, error: true);
                return false;
            }

            if (autostart != Desktop.IsAutostartEnabled)
            {
                Desktop.SetAutostart(autostart);
            }

            RegisterHotkeys(startup: false);
            return true;
        });
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void Exit()
    {
        _session?.Close();
        foreach (var pin in _pins.ToList())
        {
            pin.Close();
        }

        _desktop.Shutdown();
    }

    public void Dispose()
    {
        _hotkeys?.Dispose();
        _hotkeys = null;
        if (_tray is not null)
        {
            _tray.IsVisible = false;
            _tray.Dispose();
            _tray = null;
        }

        _probe?.Close();
        Log.Info("Scrimshot kapandı");
    }
}
