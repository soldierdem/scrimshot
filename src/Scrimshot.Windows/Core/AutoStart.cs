using Microsoft.Win32;

namespace Scrimshot.Core;

/// <summary>HKCU\...\Run anahtarı ile "Windows ile başlat" yönetimi (yönetici izni gerekmez).</summary>
public static class AutoStart
{
    public const string AutoStartArgument = "--autostart";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
                return key?.GetValue(AppPaths.AppName) is string value &&
                       value.Contains(AppPaths.ExecutablePath, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                Log.Warn("Otomatik başlatma durumu okunamadı", ex);
                return false;
            }
        }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled)
            {
                key.SetValue(AppPaths.AppName, $"\"{AppPaths.ExecutablePath}\" {AutoStartArgument}");
            }
            else if (key.GetValue(AppPaths.AppName) is not null)
            {
                key.DeleteValue(AppPaths.AppName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Otomatik başlatma ayarlanamadı", ex);
            return false;
        }
    }
}
