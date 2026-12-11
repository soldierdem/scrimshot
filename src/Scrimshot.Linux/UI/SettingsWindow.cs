using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Scrimshot.Linux.Platform;
using Scrimshot.Services;
using AppSettings = Scrimshot.Models.AppSettings;
using ImageFormatKind = Scrimshot.Models.ImageFormatKind;

namespace Scrimshot.Linux.UI;

/// <summary>Ayarlar: genel, kısayol, kaydetme, metin tanıma, web araması.</summary>
public sealed class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Func<AppSettings, bool, bool> _save;
    private readonly CheckBox _notifications = new() { Content = "Kopyalama/kaydetme bildirimlerini göster" };
    private readonly CheckBox _startupNotification = new() { Content = "Başlarken \"Scrimshot çalışıyor\" bildirimi" };
    private readonly CheckBox _autostart = new() { Content = "Oturum açıldığında başlat" };
    private readonly TextBox _hotkey = new() { IsReadOnly = true, Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _hotkeyAlt = new() { IsReadOnly = true, Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _saveDirectory = new() { MinWidth = 300 };
    private readonly TextBox _template = new();
    private readonly RadioButton _png = new() { Content = "PNG", GroupName = "fmt" };
    private readonly RadioButton _jpg = new() { Content = "JPG", GroupName = "fmt" };
    private readonly Slider _quality = new() { Minimum = 50, Maximum = 100, Width = 200, TickFrequency = 1, IsSnapToTickEnabled = true };
    private readonly TextBlock _qualityText = Forge.Mono(string.Empty, 12);
    private readonly ComboBox _ocrLanguage = new() { Width = 220 };
    private readonly TextBlock _ocrStatus = new() { Classes = { "caption" } };
    private readonly Dictionary<string, RadioButton> _engines = new();

    public SettingsWindow(AppSettings settings, Func<AppSettings, bool, bool> save)
    {
        _settings = settings.Clone();
        _save = save;

        Title = "Scrimshot · Ayarlar";
        Width = 560;
        Height = 720;
        MinWidth = 480;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = (IBrush)Application.Current!.FindResource("ForgeBackground")!;
        Icon = AppIcon.Window;

        var body = new StackPanel { Margin = new Thickness(28, 6, 28, 20) };
        body.Children.Add(Header());

        body.Children.Add(Section("GENEL"));
        body.Children.Add(Row(_notifications));
        body.Children.Add(Row(_startupNotification));
        body.Children.Add(Row(_autostart));

        body.Children.Add(Section("KISAYOLLAR"));
        body.Children.Add(Row(Labeled("Ekran görüntüsü al", HotkeyRow(_hotkey))));
        body.Children.Add(Row(Labeled("Alternatif", HotkeyRow(_hotkeyAlt))));
        body.Children.Add(Caption(LinuxPaths.IsWayland
            ? "Wayland genel kısayollara izin vermez. Masaüstü ayarlarından (Klavye → Özel kısayollar) bir tuşa şu komutu atayın:  scrimshot --capture"
            : "Kutuya tıklayıp kısayola basın; Backspace temizler. Masaüstünüz PrintScreen'i kullanıyorsa ya alternatifi kullanın ya da masaüstü ayarlarından PrintScreen'i  scrimshot --capture  komutuna atayın."));

        body.Children.Add(Section("KAYDETME"));
        var browse = new Button { Content = "Seç…", MinWidth = 72, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        browse.Click += async (_, _) => await BrowseFolderAsync();
        var dirRow = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        dirRow.Children.Add(browse);
        dirRow.Children.Add(_saveDirectory);
        body.Children.Add(Row(Labeled("Klasör", dirRow)));
        body.Children.Add(Row(Labeled("Dosya adı şablonu", _template)));
        body.Children.Add(Caption("Belirteçler: {date} {time} {width} {height} {counter}"));
        var formats = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        formats.Children.Add(_png);
        formats.Children.Add(_jpg);
        body.Children.Add(Row(Labeled("Varsayılan biçim", formats)));
        var quality = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        quality.Children.Add(_quality);
        quality.Children.Add(_qualityText);
        body.Children.Add(Row(Labeled("JPG kalitesi", quality)));

        body.Children.Add(Section("METİN TANIMA"));
        _ocrLanguage.ItemsSource = new[] { "Otomatik (Türkçe + İngilizce)", "Türkçe", "İngilizce" };
        body.Children.Add(Row(Labeled("Dil", _ocrLanguage)));
        body.Children.Add(_ocrStatus);

        body.Children.Add(Section("WEB ARAMASI"));
        var engines = new WrapPanel();
        foreach (var (id, name) in SearchEngines.All)
        {
            var radio = new RadioButton { Content = name, GroupName = "engine", Margin = new Thickness(0, 0, 16, 0) };
            _engines[id] = radio;
            engines.Children.Add(radio);
        }

        body.Children.Add(Row(Labeled("Metin araması", engines)));
        body.Children.Add(Caption("Görsel araması seçili alanı yalnızca siz düğmeye bastığınızda Google Lens'e yükler. Metin araması önce ekrandaki metni cihazınızda tanır, ardından yalnızca metni seçili motorda arar."));

        var scroll = new ScrollViewer { Content = body };
        var cancel = new Button { Content = "Vazgeç", Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => Close();
        var ok = new Button { Content = "Kaydet", Classes = { "accent" }, IsDefault = true };
        ok.Click += (_, _) => Apply();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(20, 12) };
        actions.Children.Add(cancel);
        actions.Children.Add(ok);
        var footer = new Border { BorderBrush = (IBrush)Application.Current!.FindResource("ForgeHairline")!, BorderThickness = new Thickness(0, 1, 0, 0), Child = actions };

        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(scroll);
        Content = root;

        _quality.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                _qualityText.Text = ((int)_quality.Value).ToString();
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };

        LoadValues();
        _ = UpdateOcrStatusAsync();
    }

    private void LoadValues()
    {
        _notifications.IsChecked = _settings.ShowNotifications;
        _startupNotification.IsChecked = _settings.ShowStartupNotification;
        _autostart.IsChecked = Desktop.IsAutostartEnabled;
        _hotkey.Text = _settings.Hotkeys.Capture;
        _hotkeyAlt.Text = _settings.Hotkeys.CaptureAlternative;
        _saveDirectory.Text = _settings.SaveDirectory;
        _template.Text = _settings.FileNameTemplate;
        _png.IsChecked = _settings.DefaultFormat == ImageFormatKind.Png;
        _jpg.IsChecked = _settings.DefaultFormat == ImageFormatKind.Jpg;
        _quality.Value = Math.Clamp(_settings.JpegQuality, 50, 100);
        _qualityText.Text = ((int)_quality.Value).ToString();
        _ocrLanguage.SelectedIndex = _settings.OcrLanguage switch { "tr" => 1, "en" => 2, _ => 0 };
        if (_engines.TryGetValue(_settings.SearchEngine, out var engine))
        {
            engine.IsChecked = true;
        }
    }

    private void Apply()
    {
        _settings.ShowNotifications = _notifications.IsChecked == true;
        _settings.ShowStartupNotification = _startupNotification.IsChecked == true;
        _settings.Hotkeys.Capture = _hotkey.Text ?? string.Empty;
        _settings.Hotkeys.CaptureAlternative = _hotkeyAlt.Text ?? string.Empty;
        _settings.SaveDirectory = _saveDirectory.Text?.Trim() ?? string.Empty;
        _settings.FileNameTemplate = _template.Text?.Trim() ?? string.Empty;
        _settings.DefaultFormat = _jpg.IsChecked == true ? ImageFormatKind.Jpg : ImageFormatKind.Png;
        _settings.JpegQuality = (int)_quality.Value;
        _settings.OcrLanguage = _ocrLanguage.SelectedIndex switch { 1 => "tr", 2 => "en", _ => "auto" };
        _settings.SearchEngine = _engines.FirstOrDefault(e => e.Value.IsChecked == true).Key ?? SearchEngines.Google;

        if (_save(_settings, _autostart.IsChecked == true))
        {
            Close();
        }
    }

    private async Task BrowseFolderAsync()
    {
        var start = await StorageProvider.TryGetFolderFromPathAsync(_saveDirectory.Text ?? LinuxPaths.DefaultSaveDirectory);
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Kayıt klasörü",
            AllowMultiple = false,
            SuggestedStartLocation = start,
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            _saveDirectory.Text = path;
        }
    }

    private async Task UpdateOcrStatusAsync()
    {
        if (!TesseractOcr.IsInstalled)
        {
            _ocrStatus.Text = "Tesseract kurulu değil. Kurmak için:  sudo apt install tesseract-ocr tesseract-ocr-tur";
            return;
        }

        var languages = await TesseractOcr.GetLanguagesAsync();
        _ocrStatus.Text = languages.Count == 0
            ? "Tesseract kurulu ama dil paketi bulunamadı."
            : "Tesseract dilleri: " + string.Join(", ", languages) + (languages.Contains("tur") ? string.Empty : "  ·  Türkçe için: sudo apt install tesseract-ocr-tur");
    }

    private Control HotkeyRow(TextBox box)
    {
        box.KeyDown += (_, e) =>
        {
            e.Handled = true;
            if (e.Key is Key.Back or Key.Delete && e.KeyModifiers == KeyModifiers.None)
            {
                box.Text = string.Empty;
                return;
            }

            if (LinuxHotkey.FromAvalonia(e.Key, e.KeyModifiers) is { } text)
            {
                box.Text = text;
            }
        };
        return box;
    }

    private Control Header()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 18, 0, 4) };
        panel.Children.Add(new Image { Source = AppIcon.Bitmap(64), Width = 32, Height = 32 });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = "Scrimshot", FontSize = 18, FontWeight = FontWeight.SemiBold });
        text.Children.Add(Forge.Mono($"v{AppIcon.Version} · Linux · {LinuxPaths.SessionName}", 11));
        panel.Children.Add(text);
        return panel;
    }

    private static TextBlock Section(string title) => new() { Text = title, Classes = { "section" } };

    private static TextBlock Caption(string text) => new() { Text = text, Classes = { "caption" }, Margin = new Thickness(0, 2, 0, 6) };

    private static Control Row(Control content) => new Border { Classes = { "row" }, Child = content };

    private static Control Labeled(string label, Control control)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("170,*") };
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(text);
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return grid;
    }
}
