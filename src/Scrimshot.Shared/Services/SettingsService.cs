using System.Text.Json;
using System.Text.Json.Serialization;
using Scrimshot.Core;
using Scrimshot.Models;

namespace Scrimshot.Services;

/// <summary>Ayarları JSON dosyasından okur/yazar (bozuk dosyada .bak yedeği alıp varsayılanlarla devam eder).</summary>
public sealed class SettingsService
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly string _file;
    private readonly string _defaultSaveDirectory;

    public SettingsService(string settingsFile, string defaultSaveDirectory)
    {
        _file = settingsFile;
        _defaultSaveDirectory = defaultSaveDirectory;
        Current = new AppSettings().Normalize(defaultSaveDirectory);
    }

    public AppSettings Current { get; private set; }

    public string FilePath => _file;

    /// <summary>Ayarlar kaydedildiğinde tetiklenir.</summary>
    public event EventHandler? Changed;

    public void Load()
    {
        try
        {
            if (File.Exists(_file))
            {
                var json = File.ReadAllText(_file);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                Current = (loaded ?? new AppSettings()).Normalize(_defaultSaveDirectory);
                return;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Ayar dosyası okunamadı; varsayılanlar kullanılıyor", ex);
            try
            {
                File.Copy(_file, _file + ".bak", overwrite: true);
            }
            catch
            {
                // Yedek alınamazsa da varsayılanlarla devam et.
            }
        }

        Current = new AppSettings().Normalize(_defaultSaveDirectory);
        Write(Current);
    }

    public bool Save(AppSettings settings)
    {
        var normalized = settings.Clone().Normalize(_defaultSaveDirectory);
        if (!Write(normalized))
        {
            return false;
        }

        Current = normalized;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private bool Write(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var temp = _file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temp, _file, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Ayar dosyası yazılamadı", ex);
            return false;
        }
    }
}
