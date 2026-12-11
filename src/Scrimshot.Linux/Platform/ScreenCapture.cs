using Scrimshot.Core;

namespace Scrimshot.Linux.Platform;

/// <summary>Kullanıcıya gösterilebilir yakalama hatası.</summary>
public sealed class CaptureException : Exception
{
    public CaptureException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}

/// <summary>Oturuma göre en uygun yöntemle tüm masaüstünün görüntüsünü alır.</summary>
public static class ScreenCapture
{
    /// <summary>Test ve geliştirme için: yakalama yerine bu dosya kullanılır (<c>--image</c>).</summary>
    public static string? OverrideImagePath { get; set; }

    public static async Task<ScreenImage> CaptureAsync(CancellationToken cancellationToken = default)
    {
        if (OverrideImagePath is { } image)
        {
            return await Task.Run(() => ScreenImage.Load(image), cancellationToken);
        }

        var errors = new List<string>();
        if (LinuxPaths.IsWayland)
        {
            try
            {
                return await PortalCapture.CaptureAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new CaptureException("Ekran görüntüsü izni verilmedi.");
            }
            catch (Exception ex)
            {
                Log.Warn("Portal ile ekran görüntüsü alınamadı", ex);
                errors.Add("portal: " + ex.Message);
            }
        }
        else if (LinuxPaths.IsX11)
        {
            try
            {
                return await Task.Run(X11Capture.CaptureRoot, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log.Warn("XGetImage ile ekran görüntüsü alınamadı", ex);
                errors.Add("X11: " + ex.Message);
            }
        }

        foreach (var (tool, args) in ExternalTools(LinuxPaths.IsWayland))
        {
            if (Shell.Which(tool) is not { } exe)
            {
                continue;
            }

            var file = Path.Combine(LinuxPaths.RuntimeDirectory, $"scrimshot-{Guid.NewGuid():N}.png");
            try
            {
                var result = await Shell.RunAsync(exe, args.Select(a => a.Replace("{file}", file)), timeout: TimeSpan.FromSeconds(20), cancellationToken: cancellationToken);
                if (result.Success && File.Exists(file))
                {
                    return await Task.Run(() => ScreenImage.Load(file), cancellationToken);
                }

                errors.Add($"{tool}: çıkış kodu {result.ExitCode} {result.StdErr.Trim()}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors.Add($"{tool}: {ex.Message}");
            }
            finally
            {
                try
                {
                    File.Delete(file);
                }
                catch
                {
                    // Önemli değil.
                }
            }
        }

        var hint = LinuxPaths.IsWayland
            ? "xdg-desktop-portal (ve masaüstünüze uygun arka ucu) ya da grim kurulu olmalı."
            : "X11 bağlantısı kurulamadı.";
        throw new CaptureException($"Ekran görüntüsü alınamadı. {hint}\n{string.Join("\n", errors)}");
    }

    /// <summary>Yedek komut satırı araçları (öncelik sırasıyla).</summary>
    internal static IEnumerable<(string Tool, string[] Args)> ExternalTools(bool wayland)
    {
        if (wayland)
        {
            yield return ("grim", ["{file}"]);
            yield return ("spectacle", ["--background", "--nonotify", "--fullscreen", "--output", "{file}"]);
            yield return ("gnome-screenshot", ["--file={file}"]);
        }
        else
        {
            yield return ("maim", ["{file}"]);
            yield return ("scrot", ["--overwrite", "{file}"]);
            yield return ("import", ["-window", "root", "{file}"]);
        }
    }
}
