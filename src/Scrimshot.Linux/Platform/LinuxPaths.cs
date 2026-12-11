namespace Scrimshot.Linux.Platform;

/// <summary>XDG Base Directory kurallarına göre uygulama konumları ve oturum türü.</summary>
public static class LinuxPaths
{
    public const string AppId = "scrimshot";

    public static string Home { get; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>$XDG_CONFIG_HOME/scrimshot (varsayılan ~/.config/scrimshot).</summary>
    public static string ConfigDirectory { get; } = Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), AppId);

    /// <summary>$XDG_STATE_HOME/scrimshot (varsayılan ~/.local/state/scrimshot) — günlükler.</summary>
    public static string StateDirectory { get; } = Path.Combine(Xdg("XDG_STATE_HOME", Path.Combine(".local", "state")), AppId);

    public static string SettingsFile { get; } = Path.Combine(ConfigDirectory, "settings.json");

    public static string LogFile { get; } = Path.Combine(StateDirectory, "scrimshot.log");

    /// <summary>~/.config/autostart/scrimshot.desktop — oturum açılışında başlatma.</summary>
    public static string AutostartFile { get; } = Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "autostart", AppId + ".desktop");

    /// <summary>Resimler/Scrimshot (XDG_PICTURES_DIR, .NET user-dirs.dirs dosyasını okur).</summary>
    public static string DefaultSaveDirectory { get; } = Path.Combine(PicturesDirectory(), "Scrimshot");

    /// <summary>Kullanıcıya özel çalışma zamanı klasörü (tek örnek soketi, geçici dosyalar).</summary>
    public static string RuntimeDirectory
    {
        get
        {
            var dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            return !string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) ? dir : Path.GetTempPath();
        }
    }

    public static string SocketPath => Path.Combine(RuntimeDirectory, $"{AppId}-{Environment.UserName}.sock");

    /// <summary>Wayland oturumu mu? (Avalonia XWayland üzerinden çalışır; ekran görüntüsü portal ile alınır.)</summary>
    public static bool IsWayland =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ||
        string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase);

    /// <summary>Saf X11 oturumu mu? (XGetImage ve genel kısayollar yalnızca burada güvenilir çalışır.)</summary>
    public static bool IsX11 => !IsWayland && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"));

    public static string SessionName => IsWayland ? "Wayland" : IsX11 ? "X11" : OperatingSystem.IsLinux() ? "bilinmiyor" : Environment.OSVersion.Platform.ToString();

    public static string EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
        return path;
    }

    private static string Xdg(string variable, string fallbackRelativeToHome)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        return !string.IsNullOrWhiteSpace(value) && Path.IsPathRooted(value) ? value : Path.Combine(Home, fallbackRelativeToHome);
    }

    private static string PicturesDirectory()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        return string.IsNullOrWhiteSpace(pictures) ? Path.Combine(Home, "Pictures") : pictures;
    }
}
