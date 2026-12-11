using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Scrimshot.Models;
using Scrimshot.Services;
using Scrimshot.UI;

namespace Scrimshot.Core;

/// <summary>
/// Uygulamanın kompozisyon kökü: servisleri oluşturur, tray/kısayol olaylarını yakalama
/// akışına bağlar ve <see cref="IImageActions"/> eylemlerini (kopyala, kaydet, pinle, OCR) uygular.
/// </summary>
public sealed class AppController : IImageActions, IDisposable
{
    private readonly Dispatcher _dispatcher = Application.Current.Dispatcher;
    private readonly SettingsService _settings = new(AppPaths.SettingsFile, AppPaths.DefaultSaveDirectory);
    private readonly ImageExportService _export;
    private readonly NotificationService _notifications;
    private readonly PinService _pins;
    private MessageWindow? _messageWindow;
    private HotkeyService? _hotkeys;
    private TrayIconService? _tray;
    private TrayMenu? _trayMenu;
    private HistoryService? _history;
    private OverlayWindow? _overlay;
    private HistoryWindow? _historyWindow;
    private SettingsWindow? _settingsWindow;
    private bool _capturing;
    private bool _disposed;

    public AppController()
    {
        _export = new ImageExportService(_settings);
        _notifications = new NotificationService(_settings);
        _pins = new PinService(this);
    }

    public void Start(bool launchedAtStartup)
    {
        _settings.Load();
        _history = new HistoryService(_settings, _dispatcher);

        _messageWindow = new MessageWindow();
        _hotkeys = new HotkeyService(_messageWindow);
        _hotkeys.Pressed += _ => StartCapture();

        _tray = new TrayIconService(_messageWindow, "Scrimshot");
        _tray.LeftClick += (_, _) => StartCapture();
        _tray.RightClick += (_, _) => ShowTrayMenu();
        _tray.Show();

        _trayMenu = new TrayMenu(
            capture: () => StartCapture(),
            colorPicker: () => StartCapture(CaptureMode.ColorPicker),
            history: OpenHistory,
            closePins: _pins.CloseAll,
            settings: OpenSettings,
            exit: Exit);

        var problems = RegisterHotkeys();
        UpdateTooltip();

        // Yakalama penceresini önceden oluştur: ilk PrintScreen'de XAML yükleme gecikmesi olmaz.
        _overlay = new OverlayWindow(this, _settings);
        _overlay.CaptureEnded += (_, _) =>
        {
            _capturing = false;
            MemoryHelper.ScheduleTrim(_dispatcher);
        };
        _overlay.Prewarm();

        if (problems.Count > 0)
        {
            _notifications.Show("Kısayol kaydedilemedi", string.Join(" ", problems), NotificationKind.Warning, 9000);
        }
        else if (_settings.Current.ShowStartupNotification && !launchedAtStartup)
        {
            _notifications.Show("Scrimshot çalışıyor", $"Yakalamak için {CaptureGestureText()} tuşuna basın veya tepsi ikonuna tıklayın.",
                NotificationKind.Info);
        }

        // Başlangıçtan sonra çalışma kümesini küçült (arka planda düşük RAM).
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            MemoryHelper.TrimNow();
        };
        timer.Start();
        Log.Info("Scrimshot başlatıldı.");
    }

    // ------------------------------------------------------------------ Yakalama

    public void StartCapture(CaptureMode mode = CaptureMode.Region)
    {
        if (_disposed || _overlay is null || _capturing || _overlay.IsSessionActive)
        {
            return;
        }

        _capturing = true;
        try
        {
            var capture = ScreenCaptureService.CaptureVirtualScreen();
            _overlay.Begin(capture, mode);
        }
        catch (Exception ex)
        {
            _capturing = false;
            Log.Error("Ekran yakalanamadı", ex);
            _notifications.Show("Ekran yakalanamadı", ex.Message, NotificationKind.Error);
        }
    }

    // ------------------------------------------------------------------ IImageActions

    public bool CopyImage(BitmapSource image, bool addToHistory = true)
    {
        if (!ClipboardService.SetImage(image))
        {
            _notifications.Show("Panoya kopyalanamadı", "Pano başka bir uygulama tarafından kullanılıyor olabilir.", NotificationKind.Error);
            return false;
        }

        if (addToHistory)
        {
            _history?.Add(image, HistoryAction.Copy);
        }

        _notifications.Show("Panoya kopyalandı", $"{image.PixelWidth} × {image.PixelHeight}");
        return true;
    }

    public bool SaveImage(BitmapSource image, bool addToHistory = true, Window? owner = null)
    {
        var target = _export.PromptSavePath(image.PixelWidth, image.PixelHeight, owner);
        if (target is null)
        {
            return false;
        }

        try
        {
            _export.Save(image, target.Value.Path, target.Value.Format);
        }
        catch (Exception ex)
        {
            Log.Error($"Kaydedilemedi: {target.Value.Path}", ex);
            _notifications.Show("Kaydedilemedi", ex.Message, NotificationKind.Error);
            return false;
        }

        if (addToHistory)
        {
            _history?.Add(image, HistoryAction.Save, target.Value.Path);
        }

        _notifications.Show("Kaydedildi", Path.GetFileName(target.Value.Path));
        return true;
    }

    public void PinImage(BitmapSource image, PixelRect? screenRect, bool addToHistory = true)
    {
        var rect = screenRect ?? CenteredAtCursor(image);
        _pins.Pin(image, rect);
        if (addToHistory)
        {
            _history?.Add(image, HistoryAction.Pin);
        }
    }

    public async Task<bool> CopyTextFromImageAsync(BitmapSource image, CancellationToken cancellationToken = default)
    {
        OcrOutcome outcome;
        try
        {
            outcome = await OcrService.RecognizeAsync(image, _settings.Current.OcrLanguage, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        if (!outcome.Success)
        {
            NotifyOcrFailure(outcome);
            return false;
        }

        if (!ClipboardService.SetText(outcome.Text))
        {
            _notifications.Show("Panoya kopyalanamadı", null, NotificationKind.Error);
            return false;
        }

        var lines = outcome.Text.Split('\n').Length;
        var preview = outcome.Text.Length > 90 ? outcome.Text[..90] + "…" : outcome.Text;
        _notifications.Show($"Metin kopyalandı ({lines} satır)",
            outcome.Notice is null ? preview : outcome.Notice + "\n" + preview);
        return true;
    }

    public async Task<bool> SearchImageOnWebAsync(BitmapSource image, CancellationToken cancellationToken = default)
    {
        Uri result;
        try
        {
            result = await WebSearchService.UploadToLensAsync(image, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (WebSearchException ex)
        {
            Log.Warn("Görsel arama başarısız", ex.InnerException ?? ex);
            _notifications.Show("Görsel arama yapılamadı", ex.Message, NotificationKind.Warning, 6000);
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("Görsel arama başarısız", ex);
            _notifications.Show("Görsel arama yapılamadı", ex.Message, NotificationKind.Error, 6000);
            return false;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        if (!WebSearchService.OpenInBrowser(result))
        {
            _notifications.Show("Tarayıcı açılamadı", "Varsayılan tarayıcı ayarınızı kontrol edin.", NotificationKind.Error);
            return false;
        }

        _notifications.Show("Google Lens açıldı", $"{image.PixelWidth} × {image.PixelHeight} görsel gönderildi");
        return true;
    }

    public async Task<bool> SearchTextOnWebAsync(BitmapSource image, CancellationToken cancellationToken = default)
    {
        OcrOutcome outcome;
        try
        {
            outcome = await OcrService.RecognizeAsync(image, _settings.Current.OcrLanguage, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        if (!outcome.Success)
        {
            NotifyOcrFailure(outcome);
            return false;
        }

        var engine = _settings.Current.SearchEngine;
        var uri = WebSearchService.BuildTextSearchUri(engine, outcome.Text);
        if (uri is null)
        {
            _notifications.Show("Aranacak metin yok", "Seçili alanda okunabilir bir metin bulunamadı.", NotificationKind.Warning);
            return false;
        }

        if (!WebSearchService.OpenInBrowser(uri))
        {
            _notifications.Show("Tarayıcı açılamadı", "Varsayılan tarayıcı ayarınızı kontrol edin.", NotificationKind.Error);
            return false;
        }

        var query = WebSearchService.NormalizeQuery(outcome.Text);
        _notifications.Show($"{SearchEngines.DisplayName(engine)} araması açıldı",
            query.Length > 90 ? query[..90] + "…" : query);
        return true;
    }

    private void NotifyOcrFailure(OcrOutcome outcome)
    {
        var missingLanguage = outcome.Error?.Contains("dil paketi", StringComparison.OrdinalIgnoreCase) == true;
        _notifications.Show(missingLanguage ? "OCR dili yüklü değil" : "Metin okunamadı",
            outcome.Error, NotificationKind.Warning, 7000);
    }

    public void CopyText(string text, string notification)
    {
        if (ClipboardService.SetText(text))
        {
            _notifications.Show(notification);
        }
        else
        {
            _notifications.Show("Panoya kopyalanamadı", null, NotificationKind.Error);
        }
    }

    // ------------------------------------------------------------------ Ayarlar

    /// <summary>Ayarları kaydeder ve uygular. Uygulanamayan kısımları açıklayan mesajlar döndürür.</summary>
    public IReadOnlyList<string> ApplySettings(AppSettings settings, bool autoStart)
    {
        var problems = new List<string>();
        if (!_settings.Save(settings))
        {
            problems.Add("Ayar dosyası yazılamadı.");
        }

        if (AutoStart.IsEnabled != autoStart && !AutoStart.SetEnabled(autoStart))
        {
            problems.Add("Windows ile başlatma ayarı değiştirilemedi.");
        }

        _hotkeys?.Resume();
        problems.AddRange(RegisterHotkeys());
        UpdateTooltip();
        return problems;
    }

    public void SuspendHotkeys() => _hotkeys?.Suspend();

    public void ResumeHotkeys() => _hotkeys?.Resume();

    public void ClearHistory() => _history?.Clear();

    private List<string> RegisterHotkeys()
    {
        var problems = new List<string>();
        if (_hotkeys is null)
        {
            return problems;
        }

        var cfg = _settings.Current.Hotkeys;
        Register(HotkeyService.CaptureId, cfg.Capture, "Ana kısayol");
        Register(HotkeyService.CaptureAlternativeId, cfg.CaptureAlternative, "Alternatif kısayol");
        return problems;

        void Register(int id, string text, string label)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                _hotkeys.Unregister(id);
                return;
            }

            if (!HotkeyGesture.TryParse(text, out var gesture))
            {
                _hotkeys.Unregister(id);
                problems.Add($"{label} geçersiz: \"{text}\".");
                return;
            }

            if (!_hotkeys.Register(id, gesture))
            {
                var hint = gesture.Key == System.Windows.Input.Key.PrintScreen
                    ? " Windows'un \"Print Screen tuşu ile ekran alıntısı aracını aç\" ayarını kapatın veya alternatif kısayolu kullanın."
                    : " Başka bir uygulama kullanıyor olabilir.";
                problems.Add($"{label} ({gesture}) kaydedilemedi.{hint}");
            }
        }
    }

    private string CaptureGestureText()
    {
        var cfg = _settings.Current.Hotkeys;
        if (HotkeyGesture.TryParse(cfg.Capture, out var g))
        {
            return g.ToString();
        }

        return HotkeyGesture.TryParse(cfg.CaptureAlternative, out var alt) ? alt.ToString() : "tepsi ikonu";
    }

    private void UpdateTooltip()
    {
        var alt = HotkeyGesture.TryParse(_settings.Current.Hotkeys.CaptureAlternative, out var a) ? $" / {a}" : string.Empty;
        _tray?.SetTooltip($"Scrimshot — {CaptureGestureText()}{alt} ile yakala");
    }

    // ------------------------------------------------------------------ Pencereler

    private void ShowTrayMenu() => _trayMenu?.Show(CaptureGestureText(), _pins.Count);

    public void OpenHistory()
    {
        if (_history is null)
        {
            return;
        }

        if (_historyWindow is null)
        {
            _historyWindow = new HistoryWindow(_history, this);
            _historyWindow.Closed += (_, _) => _historyWindow = null;
            _historyWindow.Show();
        }

        BringToFront(_historyWindow);
    }

    public void OpenSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(this, _settings.Current);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }

        BringToFront(_settingsWindow);
    }

    private static void BringToFront(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        WindowHelper.ForceForeground(window);
    }

    /// <summary>Pin penceresini imlecin bulunduğu yere ortalar (geçmişten pinlerken).</summary>
    private static PixelRect CenteredAtCursor(BitmapSource image)
    {
        var cursor = ScreenService.GetCursorPosition();
        var monitor = ScreenService.GetMonitorAt(cursor);
        var w = image.PixelWidth;
        var h = image.PixelHeight;
        var x = (int)cursor.X - w / 2;
        var y = (int)cursor.Y - h / 2;
        var work = monitor.WorkArea;
        x = Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - w));
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - h));
        return new PixelRect(x, y, w, h);
    }

    public void Exit()
    {
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifications.CloseAll();
        _pins.CloseAll();
        _historyWindow?.Close();
        _settingsWindow?.Close();
        _overlay?.Shutdown();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _messageWindow?.Dispose();
        _history?.Dispose();
        Log.Info("Scrimshot kapatıldı.");
    }
}
