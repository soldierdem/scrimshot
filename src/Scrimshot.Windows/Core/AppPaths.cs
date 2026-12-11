namespace Scrimshot.Core;

/// <summary>Uygulamanın dosya sistemi konumları.</summary>
public static class AppPaths
{
    public const string AppName = "Scrimshot";

    /// <summary>%APPDATA%\Scrimshot — kullanıcı ayarları (dolaşan profil).</summary>
    public static string RoamingDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);

    /// <summary>%LOCALAPPDATA%\Scrimshot — günlükler ve geçmiş arşivi.</summary>
    public static string LocalDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);

    public static string SettingsFile { get; } = Path.Combine(RoamingDirectory, "settings.json");

    public static string LogFile { get; } = Path.Combine(LocalDirectory, "logs", "scrimshot.log");

    public static string HistoryDirectory { get; } = Path.Combine(LocalDirectory, "history");

    public static string HistoryIndexFile { get; } = Path.Combine(HistoryDirectory, "index.json");

    /// <summary>Varsayılan kayıt klasörü: Resimler\Scrimshot.</summary>
    public static string DefaultSaveDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), AppName);

    /// <summary>Çalışan .exe'nin tam yolu.</summary>
    public static string ExecutablePath { get; } =
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, AppName + ".exe");

    /// <summary>Klasörün var olduğundan emin olur ve yolunu döndürür.</summary>
    public static string EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
        return path;
    }
}
