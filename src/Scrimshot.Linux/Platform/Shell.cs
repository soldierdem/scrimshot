using System.Diagnostics;
using System.Text;
using Scrimshot.Core;

namespace Scrimshot.Linux.Platform;

/// <summary>Harici komut satırı araçlarını (wl-copy, xclip, tesseract, notify-send…) güvenle çalıştırır.</summary>
public static class Shell
{
    public sealed record Result(int ExitCode, string StdOut, string StdErr)
    {
        public bool Success => ExitCode == 0;
    }

    private static readonly Dictionary<string, string?> WhichCache = new(StringComparer.Ordinal);

    /// <summary>PATH içinde çalıştırılabilir dosyayı arar; yoksa null.</summary>
    public static string? Which(string name)
    {
        lock (WhichCache)
        {
            if (WhichCache.TryGetValue(name, out var cached))
            {
                return cached;
            }

            string? found = null;
            var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = Path.Combine(dir, name);
                if (File.Exists(candidate) && IsExecutable(candidate))
                {
                    found = candidate;
                    break;
                }
            }

            WhichCache[name] = found;
            return found;
        }
    }

    /// <summary>
    /// Komutu çalıştırır ve bitmesini bekler. <paramref name="captureOutput"/> false ise çıktı yakalanmaz:
    /// arka plana çatallanıp panoyu sunmaya devam eden araçlar (wl-copy, xclip) borular açık kaldığı için
    /// aksi halde hiç bitmez.
    /// </summary>
    public static async Task<Result> RunAsync(
        string file,
        IEnumerable<string> args,
        byte[]? stdin = null,
        bool captureOutput = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            RedirectStandardInput = stdin is not null,
            RedirectStandardOutput = captureOutput,
            RedirectStandardError = captureOutput,
            StandardOutputEncoding = captureOutput ? Encoding.UTF8 : null,
            StandardErrorEncoding = captureOutput ? Encoding.UTF8 : null,
            CreateNoWindow = true,
        };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using var process = new Process { StartInfo = psi };
        process.Start();

        Task<string> stdout = captureOutput ? process.StandardOutput.ReadToEndAsync(cancellationToken) : Task.FromResult(string.Empty);
        Task<string> stderr = captureOutput ? process.StandardError.ReadToEndAsync(cancellationToken) : Task.FromResult(string.Empty);

        if (stdin is not null)
        {
            try
            {
                await process.StandardInput.BaseStream.WriteAsync(stdin, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                process.StandardInput.Close();
            }
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout ?? TimeSpan.FromSeconds(30));
        try
        {
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // Zaten bitmiş olabilir.
            }

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new TimeoutException($"{Path.GetFileName(file)} zamanında bitmedi.");
        }

        return new Result(process.ExitCode, await stdout.ConfigureAwait(false), await stderr.ConfigureAwait(false));
    }

    /// <summary>Komutu başlatır ve beklemez (dosya yöneticisi, tarayıcı gibi).</summary>
    public static bool Launch(string file, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { UseShellExecute = false };
            foreach (var a in args)
            {
                psi.ArgumentList.Add(a);
            }

            using var p = Process.Start(psi);
            return p is not null;
        }
        catch (Exception ex)
        {
            Log.Warn($"{file} başlatılamadı", ex);
            return false;
        }
    }

    /// <summary>Klasörü varsayılan dosya yöneticisinde açar.</summary>
    public static bool OpenFolder(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return Launch("explorer.exe", path);
        }

        return Which("xdg-open") is { } xdg && Launch(xdg, path);
    }

    private static bool IsExecutable(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return true;
        }

        try
        {
            var mode = File.GetUnixFileMode(path);
            return (mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
        }
        catch
        {
            return false;
        }
    }
}
