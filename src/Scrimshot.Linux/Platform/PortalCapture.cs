using Scrimshot.Core;
using Tmds.DBus.Protocol;

namespace Scrimshot.Linux.Platform;

/// <summary>
/// Wayland'de ekran görüntüsü: xdg-desktop-portal <c>org.freedesktop.portal.Screenshot</c> arayüzü.
/// GNOME ilk kullanımda bir kez izin isteyebilir.
/// </summary>
public static class PortalCapture
{
    private const string PortalService = "org.freedesktop.portal.Desktop";
    private const string PortalPath = "/org/freedesktop/portal/desktop";
    private const string RequestInterface = "org.freedesktop.portal.Request";

    public static async Task<ScreenImage> CaptureAsync(CancellationToken cancellationToken)
    {
        var address = Address.Session ?? throw new InvalidOperationException("DBus oturum veriyolu bulunamadı.");
        using var connection = new Connection(address);
        await connection.ConnectAsync();

        var token = "scrimshot" + Random.Shared.Next(100000, 999999);
        var expectedPath = RequestPath(connection.UniqueName!, token);
        var response = new TaskCompletionSource<(uint Code, string? Uri)>(TaskCreationOptions.RunContinuationsAsynchronously);

        using var expected = await WatchResponseAsync(connection, expectedPath, response);
        var handle = await connection.CallMethodAsync(CreateScreenshotCall(connection, token), static (m, _) => m.GetBodyReader().ReadObjectPathAsString(), null);
        // Eski portal sürümleri handle_token'ı yok sayıp başka bir yol döndürebilir.
        using var actual = handle != expectedPath ? await WatchResponseAsync(connection, handle, response) : null;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        await using (timeout.Token.Register(() => response.TrySetCanceled()))
        {
            var (code, uri) = await response.Task;
            if (code == 1)
            {
                throw new OperationCanceledException("Ekran görüntüsü izni verilmedi.");
            }

            if (code != 0 || string.IsNullOrEmpty(uri))
            {
                throw new InvalidOperationException($"Portal ekran görüntüsünü reddetti (yanıt {code}).");
            }

            var path = new Uri(uri).LocalPath;
            try
            {
                return ScreenImage.Load(path);
            }
            finally
            {
                DeleteIfTemporary(path);
            }
        }
    }

    private static MessageBuffer CreateScreenshotCall(Connection connection, string token)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            destination: PortalService,
            path: PortalPath,
            @interface: "org.freedesktop.portal.Screenshot",
            member: "Screenshot",
            signature: "sa{sv}",
            flags: MessageFlags.None);
        writer.WriteString(string.Empty);
        writer.WriteDictionary(new Dictionary<string, VariantValue>
        {
            ["handle_token"] = token,
            ["interactive"] = false,
            ["modal"] = false,
        });
        return writer.CreateMessage();
    }

    /// <summary>Portal istek nesnesinin yolu: /org/freedesktop/portal/desktop/request/SENDER/TOKEN.</summary>
    public static string RequestPath(string uniqueName, string token) =>
        $"{PortalPath}/request/{uniqueName.TrimStart(':').Replace('.', '_')}/{token}";

    private static async Task<IDisposable> WatchResponseAsync(Connection connection, string path, TaskCompletionSource<(uint, string?)> response)
    {
        var rule = new MatchRule
        {
            Type = MessageType.Signal,
            Interface = RequestInterface,
            Member = "Response",
            Path = path,
        };
        return await connection.AddMatchAsync(
            rule,
            static (m, _) =>
            {
                var reader = m.GetBodyReader();
                var code = reader.ReadUInt32();
                var results = reader.ReadDictionaryOfStringToVariantValue();
                return (code, results.TryGetValue("uri", out var uri) ? uri.GetString() : null);
            },
            (Exception? ex, (uint, string?) value, object? _, object? _) =>
            {
                if (ex is not null)
                {
                    response.TrySetException(ex);
                }
                else
                {
                    response.TrySetResult(value);
                }
            },
            ObserverFlags.None,
            null,
            null,
            false);
    }

    /// <summary>Portalın geçici olarak yazdığı dosyayı siler; kullanıcı klasörlerine dokunmaz.</summary>
    private static void DeleteIfTemporary(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var temporaryRoots = new[]
            {
                Path.GetTempPath(),
                "/tmp/",
                Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"),
                Environment.GetEnvironmentVariable("XDG_CACHE_HOME") ?? Path.Combine(LinuxPaths.Home, ".cache"),
            };
            if (temporaryRoots.Any(r => !string.IsNullOrEmpty(r) && full.StartsWith(Path.TrimEndingDirectorySeparator(r) + "/", StringComparison.Ordinal)))
            {
                File.Delete(full);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Geçici portal dosyası silinemedi", ex);
        }
    }
}
