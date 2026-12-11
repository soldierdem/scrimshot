using System.Net.Sockets;
using System.Text;
using Scrimshot.Core;

namespace Scrimshot.Linux.Platform;

/// <summary>
/// Unix alan soketiyle tek örnek koruması. İkinci kez çalıştırılan <c>scrimshot</c> komutunu
/// (ör. masaüstü kısayoluna atanmış <c>scrimshot --capture</c>) çalışan örneğe iletir.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Socket _listener;
    private readonly string _path;
    private readonly CancellationTokenSource _cts = new();

    private SingleInstance(Socket listener, string path)
    {
        _listener = listener;
        _path = path;
    }

    /// <summary>Gelen komut ("capture", "settings", "open").</summary>
    public event Action<string>? CommandReceived;

    /// <summary>İlk örnekse dinleyiciyi döndürür; başka bir örnek çalışıyorsa null.</summary>
    public static SingleInstance? TryAcquire(string? path = null)
    {
        path ??= LinuxPaths.SocketPath;
        if (CanConnect(path))
        {
            return null;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path); // önceki çökmüş örnekten kalan soket dosyası
            }

            var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(path));
            listener.Listen(8);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            return new SingleInstance(listener, path);
        }
        catch (SocketException ex)
        {
            // Aynı anda başlayan başka bir örnek bağlamış olabilir.
            Log.Warn("Tek örnek soketi açılamadı", ex);
            return CanConnect(path) ? null : throw new InvalidOperationException("Tek örnek soketi açılamadı.", ex);
        }
    }

    /// <summary>Çalışan örneğe komut gönderir.</summary>
    public static bool Send(string command, string? path = null)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(path ?? LinuxPaths.SocketPath));
            socket.Send(Encoding.UTF8.GetBytes(command + "\n"));
            socket.Shutdown(SocketShutdown.Both);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn("Çalışan örneğe komut gönderilemedi", ex);
            return false;
        }
    }

    public void StartListening() => _ = Task.Run(AcceptLoopAsync);

    private async Task AcceptLoopAsync()
    {
        var buffer = new byte[256];
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                using var client = await _listener.AcceptAsync(_cts.Token).ConfigureAwait(false);
                var total = 0;
                int read;
                while (total < buffer.Length && (read = await client.ReceiveAsync(buffer.AsMemory(total), SocketFlags.None, _cts.Token).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (Array.IndexOf(buffer, (byte)'\n', 0, total) >= 0)
                    {
                        break;
                    }
                }

                var command = Encoding.UTF8.GetString(buffer, 0, total).Trim();
                if (command.Length > 0)
                {
                    CommandReceived?.Invoke(command);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Log.Warn("Tek örnek soketinde hata", ex);
                await Task.Delay(200).ConfigureAwait(false);
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Dispose();
        try
        {
            File.Delete(_path);
        }
        catch
        {
            // Önemli değil.
        }
    }

    private static bool CanConnect(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(path));
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
