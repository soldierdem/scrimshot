using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using Scrimshot.Models;

namespace Scrimshot.Core;

/// <summary>
/// Uygulamanın eski adı (SnapForge) ile oluşturulmuş verileri yeni ada taşır: ayarlar, geçmiş arşivi,
/// "Windows ile başlat" kaydı. Yalnızca yeni klasörler henüz yoksa çalışır; tekrar çalıştırılması zararsızdır.
/// </summary>
public static class LegacyMigration
{
    // Ad değişikliği öncesi kullanılan ad. Kasıtlı olarak sabit metin; yeniden adlandırma araçlarına takılmasın diye parçalı.
    internal static readonly string LegacyName = "Snap" + "Forge";

    public static void Run()
    {
        MoveDirectory(Environment.SpecialFolder.ApplicationData);
        MoveDirectory(Environment.SpecialFolder.LocalApplicationData);
        FixSettingsDefaults();
        MigrateAutoStart();
    }

    private static void MoveDirectory(Environment.SpecialFolder folder)
    {
        var root = Environment.GetFolderPath(folder);
        var oldDir = Path.Combine(root, LegacyName);
        var newDir = Path.Combine(root, AppPaths.AppName);
        if (!Directory.Exists(oldDir) || Directory.Exists(newDir))
        {
            return;
        }

        try
        {
            Directory.Move(oldDir, newDir);
            Log.Info($"Eski veriler taşındı: {oldDir} → {newDir}");
        }
        catch (Exception ex)
        {
            // Eski sürüm hâlâ çalışıyorsa (dosyalar kilitli) en azından ayarları kopyala.
            Log.Warn($"Eski klasör taşınamadı: {oldDir}", ex);
            var oldSettings = Path.Combine(oldDir, "settings.json");
            if (File.Exists(oldSettings) && !File.Exists(AppPaths.SettingsFile))
            {
                AppPaths.EnsureDirectory(AppPaths.RoamingDirectory);
                File.Copy(oldSettings, AppPaths.SettingsFile);
            }
        }
    }

    /// <summary>Eski adın geçtiği varsayılan değerleri (dosya adı şablonu, kayıt klasörü) yenileriyle değiştirir.</summary>
    internal static void FixSettingsDefaults()
    {
        var file = AppPaths.SettingsFile;
        if (!File.Exists(file))
        {
            return;
        }

        try
        {
            if (JsonNode.Parse(File.ReadAllText(file)) is not JsonObject json)
            {
                return;
            }

            var changed = false;
            var oldTemplate = $"{LegacyName}_{{date}}_{{time}}";
            if (string.Equals((string?)json["fileNameTemplate"], oldTemplate, StringComparison.Ordinal))
            {
                json["fileNameTemplate"] = AppSettings.DefaultFileNameTemplate;
                changed = true;
            }

            var oldSaveDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), LegacyName);
            if (string.Equals((string?)json["saveDirectory"], oldSaveDir, StringComparison.OrdinalIgnoreCase))
            {
                json["saveDirectory"] = AppPaths.DefaultSaveDirectory;
                changed = true;
            }

            if (changed)
            {
                File.WriteAllText(file, json.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                }));
                Log.Info("Ayarlardaki eski ad varsayılanları güncellendi.");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Eski ayarlar güncellenemedi", ex);
        }
    }

    private static void MigrateAutoStart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key?.GetValue(LegacyName) is null)
            {
                return;
            }

            key.DeleteValue(LegacyName, throwOnMissingValue: false);
            AutoStart.SetEnabled(true);
            Log.Info("Windows ile başlat kaydı yeni ada taşındı.");
        }
        catch (Exception ex)
        {
            Log.Warn("Otomatik başlatma kaydı taşınamadı", ex);
        }
    }
}
