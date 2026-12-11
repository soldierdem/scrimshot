using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Scrimshot.Core;
using Scrimshot.Models;

namespace Scrimshot.Services;

/// <summary>Dosya adı şablonu, "Farklı Kaydet" penceresi ve PNG/JPG yazımı.</summary>
public sealed class ImageExportService
{
    private readonly SettingsService _settings;
    private string? _lastDirectory;

    public ImageExportService(SettingsService settings)
    {
        _settings = settings;
        _settings.Changed += (_, _) => _lastDirectory = null;
    }

    /// <summary>Şablondan dosya adı (uzantısız) üretir. Belirteçler: {date} {time} {width} {height} {counter}.</summary>
    public static string BuildFileName(string template, int width, int height, DateTime now, string? directory = null, string extension = ".png") =>
        FileNameTemplate.Build(template, width, height, now, directory, extension);

    /// <summary>"Farklı Kaydet" penceresini gösterir. İptal edilirse null döner.</summary>
    public (string Path, ImageFormatKind Format)? PromptSavePath(int width, int height, Window? owner = null)
    {
        var settings = _settings.Current;
        var directory = _lastDirectory ?? settings.SaveDirectory;
        try
        {
            AppPaths.EnsureDirectory(directory);
        }
        catch (Exception ex)
        {
            Log.Warn($"Kayıt klasörü oluşturulamadı: {directory}", ex);
            directory = AppPaths.EnsureDirectory(AppPaths.DefaultSaveDirectory);
        }

        var ext = settings.DefaultFormat == ImageFormatKind.Jpg ? ".jpg" : ".png";
        var dialog = new SaveFileDialog
        {
            Title = "Ekran görüntüsünü kaydet",
            Filter = "PNG görüntüsü (*.png)|*.png|JPEG görüntüsü (*.jpg)|*.jpg;*.jpeg",
            FilterIndex = settings.DefaultFormat == ImageFormatKind.Jpg ? 2 : 1,
            DefaultExt = ext,
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = directory,
            FileName = BuildFileName(settings.FileNameTemplate, width, height, DateTime.Now, directory, ext),
        };

        var shown = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        if (shown != true)
        {
            return null;
        }

        _lastDirectory = Path.GetDirectoryName(dialog.FileName);
        var format = Path.GetExtension(dialog.FileName).ToLowerInvariant() is ".jpg" or ".jpeg"
            ? ImageFormatKind.Jpg
            : ImageFormatKind.Png;
        return (dialog.FileName, format);
    }

    public void Save(BitmapSource image, string path, ImageFormatKind format)
    {
        var bytes = BitmapHelper.Encode(image, format, _settings.Current.JpegQuality);
        var temp = path + ".sftmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }
}
