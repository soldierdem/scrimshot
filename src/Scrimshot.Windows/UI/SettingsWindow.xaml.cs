using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Scrimshot.Core;
using Scrimshot.Models;
using Scrimshot.Services;

namespace Scrimshot.UI;

/// <summary>Ayarlar penceresi.</summary>
public partial class SettingsWindow : Window
{
    private readonly AppController _controller;
    private readonly AppSettings _working;

    public SettingsWindow(AppController controller, AppSettings current)
    {
        _controller = controller;
        _working = current.Clone();
        InitializeComponent();
        Icon = IconLoader.CreateWindowIcon();
        HeaderIcon.Source = Icon;
        SourceInitialized += (_, _) => WindowHelper.ApplyDarkTitleBar(this);
        Closed += (_, _) => _controller.ResumeHotkeys();
        LoadValues();
    }

    private void LoadValues()
    {
        AutoStartBox.IsChecked = AutoStart.IsEnabled;
        NotificationsBox.IsChecked = _working.ShowNotifications;
        StartupNotificationBox.IsChecked = _working.ShowStartupNotification;

        CaptureHotkeyBox.GestureText = Display(_working.Hotkeys.Capture);
        AlternativeHotkeyBox.GestureText = Display(_working.Hotkeys.CaptureAlternative);

        SaveDirectoryBox.Text = _working.SaveDirectory;
        TemplateBox.Text = _working.FileNameTemplate;
        FormatPng.IsChecked = _working.DefaultFormat == ImageFormatKind.Png;
        FormatJpg.IsChecked = _working.DefaultFormat == ImageFormatKind.Jpg;
        QualitySlider.Value = Math.Clamp(_working.JpegQuality, 40, 100);
        UpdateQualityUi();

        HistoryEnabledBox.IsChecked = _working.EnableHistory;
        HistoryLimitSlider.Value = Math.Clamp(Math.Round(_working.MaxHistoryItems / 50.0) * 50, 50, 2000);
        HistoryLimitValue.Text = ((int)HistoryLimitSlider.Value).ToString();

        OcrAuto.IsChecked = _working.OcrLanguage == "auto";
        OcrTr.IsChecked = _working.OcrLanguage == "tr";
        OcrEn.IsChecked = _working.OcrLanguage == "en";
        UpdateOcrLanguages();

        var engine = SearchEngines.Normalize(_working.SearchEngine);
        SearchGoogle.IsChecked = engine == SearchEngines.Google;
        SearchBing.IsChecked = engine == SearchEngines.Bing;
        SearchDuck.IsChecked = engine == SearchEngines.DuckDuckGo;
        SearchYandex.IsChecked = engine == SearchEngines.Yandex;

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        VersionText.Text = $"v{version}";
        AboutText.Text = AppPaths.SettingsFile;
        AboutText.ToolTip = "Ayar dosyası";
        UpdateTemplatePreview();
    }

    private static string Display(string gesture) =>
        HotkeyGesture.TryParse(gesture, out var g) ? g.ToString() : string.Empty;

    private void UpdateOcrLanguages()
    {
        try
        {
            var tags = OcrService.AvailableLanguageTags;
            var hasTr = tags.Any(t => t.StartsWith("tr", StringComparison.OrdinalIgnoreCase));
            var hasEn = tags.Any(t => t.StartsWith("en", StringComparison.OrdinalIgnoreCase));
            var list = tags.Count == 0 ? "yok" : string.Join(", ", tags);
            OcrLanguagesText.Text = hasTr && hasEn
                ? $"Yüklü OCR dilleri: {list}"
                : $"Yüklü OCR dilleri: {list}. Eksik: {(hasTr ? string.Empty : "Türkçe ")}{(hasEn ? string.Empty : "İngilizce ")}— {OcrService.LanguageHelp}";
        }
        catch (Exception ex)
        {
            OcrLanguagesText.Text = "OCR dilleri okunamadı: " + ex.Message;
        }
    }

    private void UpdateQualityUi()
    {
        if (QualityValue is null || QualitySlider is null || FormatJpg is null)
        {
            return;
        }

        QualityValue.Text = ((int)QualitySlider.Value).ToString();
        QualitySlider.IsEnabled = FormatJpg.IsChecked == true;
        QualityValue.Opacity = QualitySlider.IsEnabled ? 1.0 : 0.45;
    }

    private void UpdateTemplatePreview()
    {
        if (TemplatePreview is null || TemplateBox is null || FormatJpg is null)
        {
            return;
        }

        var ext = FormatJpg.IsChecked == true ? ".jpg" : ".png";
        var template = string.IsNullOrWhiteSpace(TemplateBox.Text) ? AppSettings.DefaultFileNameTemplate : TemplateBox.Text;
        TemplatePreview.Text = "→ " + ImageExportService.BuildFileName(template, 1280, 720, DateTime.Now) + ext;
    }

    private void OnTemplateChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => UpdateTemplatePreview();

    private void OnFormatChanged(object sender, RoutedEventArgs e)
    {
        UpdateTemplatePreview();
        UpdateQualityUi();
    }

    private void OnQualityChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateQualityUi();

    private void OnHistoryLimitChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (HistoryLimitValue is not null)
        {
            HistoryLimitValue.Text = ((int)HistoryLimitSlider.Value).ToString();
        }
    }

    private void OnHotkeyFocus(object sender, KeyboardFocusChangedEventArgs e) => _controller.SuspendHotkeys();

    private void OnHotkeyBlur(object sender, KeyboardFocusChangedEventArgs e) => _controller.ResumeHotkeys();

    private void OnOpenKeyboardSettings(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:easeofaccess-keyboard") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn("Windows ayarları açılamadı", ex);
        }
    }

    private void OnBrowseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Varsayılan kayıt klasörünü seçin",
            InitialDirectory = Directory.Exists(SaveDirectoryBox.Text) ? SaveDirectoryBox.Text : AppPaths.DefaultSaveDirectory,
        };
        if (dialog.ShowDialog(this) == true)
        {
            SaveDirectoryBox.Text = dialog.FolderName;
        }
    }

    private void OnOpenHistoryFolder(object sender, RoutedEventArgs e)
    {
        AppPaths.EnsureDirectory(AppPaths.HistoryDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.HistoryDirectory}\"") { UseShellExecute = true });
    }

    private void OnClearHistory(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this, "Geçmiş arşivindeki tüm görüntüler kalıcı olarak silinecek. Devam edilsin mi?",
            "Geçmişi temizle", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
        {
            _controller.ClearHistory();
            ShowStatus("Geçmiş temizlendi.", error: false);
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var directory = SaveDirectoryBox.Text.Trim();
        if (string.IsNullOrEmpty(directory))
        {
            directory = AppPaths.DefaultSaveDirectory;
        }

        try
        {
            AppPaths.EnsureDirectory(Path.GetFullPath(directory));
        }
        catch (Exception ex)
        {
            ShowStatus("Kayıt klasörü kullanılamıyor: " + ex.Message, error: true);
            return;
        }

        if (!string.IsNullOrEmpty(CaptureHotkeyBox.GestureText) &&
            string.Equals(CaptureHotkeyBox.GestureText, AlternativeHotkeyBox.GestureText, StringComparison.OrdinalIgnoreCase))
        {
            ShowStatus("İki kısayol aynı olamaz.", error: true);
            return;
        }

        _working.ShowNotifications = NotificationsBox.IsChecked == true;
        _working.ShowStartupNotification = StartupNotificationBox.IsChecked == true;
        _working.Hotkeys.Capture = CaptureHotkeyBox.GestureText;
        _working.Hotkeys.CaptureAlternative = AlternativeHotkeyBox.GestureText;
        _working.SaveDirectory = Path.GetFullPath(directory);
        _working.FileNameTemplate = string.IsNullOrWhiteSpace(TemplateBox.Text) ? AppSettings.DefaultFileNameTemplate : TemplateBox.Text.Trim();
        _working.DefaultFormat = FormatJpg.IsChecked == true ? ImageFormatKind.Jpg : ImageFormatKind.Png;
        _working.JpegQuality = (int)QualitySlider.Value;
        _working.EnableHistory = HistoryEnabledBox.IsChecked == true;
        _working.MaxHistoryItems = (int)HistoryLimitSlider.Value;
        _working.OcrLanguage = OcrTr.IsChecked == true ? "tr" : OcrEn.IsChecked == true ? "en" : "auto";
        _working.SearchEngine = SearchBing.IsChecked == true ? SearchEngines.Bing
            : SearchDuck.IsChecked == true ? SearchEngines.DuckDuckGo
            : SearchYandex.IsChecked == true ? SearchEngines.Yandex
            : SearchEngines.Google;

        var problems = _controller.ApplySettings(_working, AutoStartBox.IsChecked == true);
        if (problems.Count > 0)
        {
            ShowStatus("Ayarlar kaydedildi, ancak: " + string.Join(" ", problems), error: true);
            return;
        }

        Close();
    }

    private void ShowStatus(string text, bool error)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(error ? "WarningBrush" : "SuccessBrush");
    }
}
