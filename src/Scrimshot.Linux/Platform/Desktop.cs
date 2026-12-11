using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Scrimshot.Core;

namespace Scrimshot.Linux.Platform;

/// <summary>Masaüstü bütünleşmesi: pano, bildirimler, oturumla başlatma.</summary>
public static class Desktop
{
    /// <summary>PNG görüntüsünü panoya koyar (Wayland: wl-copy, X11: xclip, son çare: Avalonia panosu).</summary>
    public static async Task<bool> SetClipboardImageAsync(byte[] png, TopLevel? topLevel)
    {
        if (LinuxPaths.IsWayland && Shell.Which("wl-copy") is { } wlCopy &&
            await TryRunAsync(wlCopy, ["--type", "image/png"], png))
        {
            return true;
        }

        if (Shell.Which("xclip") is { } xclip &&
            await TryRunAsync(xclip, ["-selection", "clipboard", "-t", "image/png", "-i"], png))
        {
            return true;
        }

        if (topLevel?.Clipboard is not { } clipboard)
        {
            return false;
        }

        try
        {
#pragma warning disable CS0618 // Avalonia 11'de görüntü için tek yol DataObject.
            var data = new DataObject();
            data.Set("image/png", png);
            await clipboard.SetDataObjectAsync(data);
#pragma warning restore CS0618
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("Görüntü panoya konamadı", ex);
            return false;
        }
    }

    /// <summary>Metni panoya koyar.</summary>
    public static async Task<bool> SetClipboardTextAsync(string text, TopLevel? topLevel)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        if (LinuxPaths.IsWayland && Shell.Which("wl-copy") is { } wlCopy &&
            await TryRunAsync(wlCopy, ["--type", "text/plain;charset=utf-8"], bytes))
        {
            return true;
        }

        if (topLevel?.Clipboard is { } clipboard)
        {
            try
            {
                await clipboard.SetTextAsync(text);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("Metin panoya konamadı", ex);
            }
        }

        return Shell.Which("xclip") is { } xclip &&
               await TryRunAsync(xclip, ["-selection", "clipboard", "-i"], bytes);
    }

    /// <summary>Masaüstü bildirimi (notify-send). Kurulu değilse yalnızca günlüğe yazar.</summary>
    public static void Notify(string title, string body, bool error = false)
    {
        Log.Info($"Bildirim: {title} — {body}");
        if (Shell.Which("notify-send") is not { } notify)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Shell.RunAsync(notify,
                [
                    "--app-name=Scrimshot",
                    "--icon=" + IconName,
                    "--expire-time=" + (error ? "6000" : "2500"),
                    "--urgency=" + (error ? "normal" : "low"),
                    "--hint=string:x-canonical-private-synchronous:scrimshot",
                    title,
                    body,
                ], timeout: TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Warn("Bildirim gösterilemedi", ex);
            }
        });
    }

    /// <summary>Bildirimlerde kullanılacak ikon: kuruluysa tema adı, değilse paketteki PNG.</summary>
    private static string IconName
    {
        get
        {
            var bundled = Path.Combine(AppContext.BaseDirectory, "scrimshot.png");
            return File.Exists("/usr/share/icons/hicolor/256x256/apps/scrimshot.png") || !File.Exists(bundled) ? "scrimshot" : bundled;
        }
    }

    public static bool IsAutostartEnabled => File.Exists(LinuxPaths.AutostartFile);

    /// <summary>~/.config/autostart altında .desktop dosyası oluşturur veya siler.</summary>
    public static bool SetAutostart(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                File.Delete(LinuxPaths.AutostartFile);
                return true;
            }

            var exe = Environment.ProcessPath ?? "scrimshot";
            if (exe.StartsWith("/opt/scrimshot/", StringComparison.Ordinal))
            {
                exe = "scrimshot"; // paket kurulumu: /usr/bin bağlantısı üzerinden, güncellemelerde yol değişmesin
            }

            Directory.CreateDirectory(Path.GetDirectoryName(LinuxPaths.AutostartFile)!);
            File.WriteAllText(LinuxPaths.AutostartFile,
                "[Desktop Entry]\n" +
                "Type=Application\n" +
                "Name=Scrimshot\n" +
                "Comment=Ekran görüntüsü aracı\n" +
                $"Exec={exe} --autostart\n" +
                "Icon=scrimshot\n" +
                "Terminal=false\n" +
                "X-GNOME-Autostart-enabled=true\n");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Oturumla başlatma ayarlanamadı", ex);
            return false;
        }
    }

    private static async Task<bool> TryRunAsync(string file, string[] args, byte[] stdin)
    {
        try
        {
            var result = await Shell.RunAsync(file, args, stdin, captureOutput: false, timeout: TimeSpan.FromSeconds(5));
            return result.Success;
        }
        catch (Exception ex)
        {
            Log.Warn($"{Path.GetFileName(file)} çalıştırılamadı", ex);
            return false;
        }
    }
}
