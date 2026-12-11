namespace Scrimshot.Models;

/// <summary>%APPDATA%\Scrimshot\settings.json dosyasında saklanan kullanıcı ayarları.</summary>
public sealed class AppSettings
{
    public const string DefaultFileNameTemplate = "Scrimshot_{date}_{time}";
    public const string DefaultCaptureHotkey = "PrintScreen";
    public const string DefaultAlternativeHotkey = "Ctrl+Alt+Shift+S";

    public HotkeySettings Hotkeys { get; set; } = new();

    /// <summary>Kaydet penceresinin açılacağı varsayılan klasör.</summary>
    public string SaveDirectory { get; set; } = string.Empty;

    /// <summary>Dosya adı şablonu. Belirteçler: {date}, {time}, {width}, {height}, {counter}.</summary>
    public string FileNameTemplate { get; set; } = DefaultFileNameTemplate;

    public ImageFormatKind DefaultFormat { get; set; } = ImageFormatKind.Png;

    /// <summary>JPG kalitesi (1–100).</summary>
    public int JpegQuality { get; set; } = 92;

    /// <summary>"Panoya kopyalandı" gibi sessiz bildirimleri göster.</summary>
    public bool ShowNotifications { get; set; } = true;

    /// <summary>Uygulama başlarken "Scrimshot çalışıyor" bildirimi.</summary>
    public bool ShowStartupNotification { get; set; } = true;

    /// <summary>Kopyalanan/kaydedilen/pinlenen görüntüleri geçmiş arşivine ekle.</summary>
    public bool EnableHistory { get; set; } = true;

    /// <summary>Arşivde tutulacak en fazla görüntü sayısı (en eskiler silinir).</summary>
    public int MaxHistoryItems { get; set; } = 300;

    /// <summary>OCR dili: "auto", "tr" veya "en".</summary>
    public string OcrLanguage { get; set; } = "auto";

    /// <summary>Metin aramasında kullanılacak motor: "google", "bing", "duckduckgo" veya "yandex".</summary>
    public string SearchEngine { get; set; } = Services.SearchEngines.Google;

    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.Hotkeys = new HotkeySettings { Capture = Hotkeys.Capture, CaptureAlternative = Hotkeys.CaptureAlternative };
        return copy;
    }

    /// <summary>Eksik/geçersiz değerleri güvenli varsayılanlarla düzeltir.</summary>
    public AppSettings Normalize(string defaultSaveDirectory)
    {
        Hotkeys ??= new HotkeySettings();
        Hotkeys.Capture ??= string.Empty;
        Hotkeys.CaptureAlternative ??= string.Empty;

        if (string.IsNullOrWhiteSpace(SaveDirectory))
        {
            SaveDirectory = defaultSaveDirectory;
        }

        if (string.IsNullOrWhiteSpace(FileNameTemplate))
        {
            FileNameTemplate = DefaultFileNameTemplate;
        }

        if (!Enum.IsDefined(DefaultFormat))
        {
            DefaultFormat = ImageFormatKind.Png;
        }

        JpegQuality = Math.Clamp(JpegQuality, 1, 100);
        MaxHistoryItems = Math.Clamp(MaxHistoryItems, 10, 5000);
        OcrLanguage = OcrLanguage?.ToLowerInvariant() switch
        {
            "tr" => "tr",
            "en" => "en",
            _ => "auto",
        };
        SearchEngine = Services.SearchEngines.Normalize(SearchEngine);
        return this;
    }
}

public sealed class HotkeySettings
{
    /// <summary>Ana yakalama kısayolu. Boş bırakılırsa devre dışı.</summary>
    public string Capture { get; set; } = AppSettings.DefaultCaptureHotkey;

    /// <summary>Alternatif yakalama kısayolu (PrintScreen'i kullanamayan klavyeler için).</summary>
    public string CaptureAlternative { get; set; } = AppSettings.DefaultAlternativeHotkey;
}
