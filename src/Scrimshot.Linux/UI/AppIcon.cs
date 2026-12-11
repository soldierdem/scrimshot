using System.Reflection;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Scrimshot.Linux.UI;

/// <summary>Gömülü uygulama ikonları ve sürüm bilgisi.</summary>
public static class AppIcon
{
    private static readonly Dictionary<int, Bitmap> Cache = new();
    private static WindowIcon? _window;

    public static string Version { get; } =
        typeof(AppIcon).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(AppIcon).Assembly.GetName().Version?.ToString(3)
        ?? "0.0.0";

    public static WindowIcon Window => _window ??= new WindowIcon(AssetLoader.Open(Uri(256)));

    public static Bitmap Bitmap(int size)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue(size, out var bitmap))
            {
                bitmap = new Bitmap(AssetLoader.Open(Uri(size)));
                Cache[size] = bitmap;
            }

            return bitmap;
        }
    }

    private static Uri Uri(int size) => new($"avares://scrimshot/Assets/icons/scrimshot-{size}.png");
}
