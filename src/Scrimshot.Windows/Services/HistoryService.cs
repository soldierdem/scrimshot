using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Scrimshot.Core;
using Scrimshot.Models;

namespace Scrimshot.Services;

/// <summary>
/// Geçmiş arşivi: görüntüler %LOCALAPPDATA%\Scrimshot\history\yyyy-MM\ altında PNG,
/// önizlemeler JPG olarak; indeks history\index.json dosyasında tutulur.
/// Disk yazma işlemleri tek bir arka plan iş parçacığında sırayla yapılır (UI donmaz).
/// </summary>
public sealed class HistoryService : IDisposable
{
    private const int ThumbnailWidth = 320;
    private const int ThumbnailHeight = 200;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly SettingsService _settings;
    private readonly Dispatcher _dispatcher;
    private readonly string _historyDirectory;
    private readonly string _indexFile;
    private readonly object _sync = new();
    private readonly List<HistoryEntry> _entries = new();
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _worker;
    private volatile bool _disposed;

    public HistoryService(SettingsService settings, Dispatcher dispatcher)
        : this(settings, dispatcher, AppPaths.HistoryDirectory)
    {
    }

    internal HistoryService(SettingsService settings, Dispatcher dispatcher, string historyDirectory)
    {
        _settings = settings;
        _dispatcher = dispatcher;
        _historyDirectory = Path.GetFullPath(historyDirectory);
        _indexFile = Path.Combine(_historyDirectory, "index.json");
        _settings.Changed += OnSettingsChanged;
        _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "Scrimshot.History" };
        _worker.SetApartmentState(ApartmentState.STA);
        _worker.Start();
        Enqueue(LoadIndex);
    }

    /// <summary>Arşiv değiştiğinde (UI iş parçacığında) tetiklenir.</summary>
    public event EventHandler? Changed;

    /// <summary>En yeniden eskiye kayıtların anlık kopyası.</summary>
    public IReadOnlyList<HistoryEntry> GetEntries()
    {
        lock (_sync)
        {
            return _entries.ToArray();
        }
    }

    public string GetImagePath(HistoryEntry entry) => Path.Combine(_historyDirectory, entry.ImageFile);

    public string GetThumbnailPath(HistoryEntry entry) => Path.Combine(_historyDirectory, entry.ThumbnailFile);

    /// <summary>Görüntüyü arşive ekler (ayarlarda kapalıysa hiçbir şey yapmaz).</summary>
    public void Add(BitmapSource image, HistoryAction action, string? savedPath = null)
    {
        if (!_settings.Current.EnableHistory)
        {
            return;
        }

        if (!image.IsFrozen)
        {
            image.Freeze();
        }

        var now = DateTime.Now;
        var id = $"{now:yyyyMMdd_HHmmss_fff}_{Random.Shared.Next(0x1000, 0xFFFF):x4}";
        var folder = now.ToString("yyyy-MM");
        var entry = new HistoryEntry
        {
            Id = id,
            CreatedAt = now,
            Width = image.PixelWidth,
            Height = image.PixelHeight,
            ImageFile = Path.Combine(folder, id + ".png"),
            ThumbnailFile = Path.Combine(folder, id + ".thumb.jpg"),
            Action = action,
            SavedPath = savedPath,
        };
        var maxItems = _settings.Current.MaxHistoryItems;

        Enqueue(() =>
        {
            Directory.CreateDirectory(Path.Combine(_historyDirectory, folder));
            File.WriteAllBytes(GetImagePath(entry), BitmapHelper.EncodePng(image));
            var thumb = BitmapHelper.CreateThumbnail(image, ThumbnailWidth, ThumbnailHeight);
            File.WriteAllBytes(GetThumbnailPath(entry), BitmapHelper.EncodeJpeg(thumb, 85));

            List<HistoryEntry> removed;
            lock (_sync)
            {
                _entries.Insert(0, entry);
                removed = _entries.Skip(maxItems).ToList();
                if (removed.Count > 0)
                {
                    _entries.RemoveRange(maxItems, removed.Count);
                }
            }

            DeleteFiles(removed);
            SaveIndex();
            RaiseChanged();
        });
    }

    public void Delete(IEnumerable<HistoryEntry> entries)
    {
        var ids = entries.Select(e => e.Id).ToHashSet();
        if (ids.Count == 0)
        {
            return;
        }

        Enqueue(() =>
        {
            List<HistoryEntry> removed;
            lock (_sync)
            {
                removed = _entries.Where(e => ids.Contains(e.Id)).ToList();
                _entries.RemoveAll(e => ids.Contains(e.Id));
            }

            DeleteFiles(removed);
            CleanupEmptyDirectories();
            SaveIndex();
            RaiseChanged();
        });
    }

    public void Clear()
    {
        Enqueue(() =>
        {
            List<HistoryEntry> removed;
            lock (_sync)
            {
                removed = _entries.ToList();
                _entries.Clear();
            }

            DeleteFiles(removed);
            CleanupEmptyDirectories();
            SaveIndex();
            RaiseChanged();
        });
    }

    /// <summary>Arşivdeki tam boyutlu görüntüyü yükler (dosyayı kilitlemez).</summary>
    public BitmapSource? LoadImage(HistoryEntry entry) => LoadBitmap(GetImagePath(entry), 0);

    public BitmapSource? LoadThumbnail(HistoryEntry entry, int decodeWidth) => LoadBitmap(GetThumbnailPath(entry), decodeWidth);

    /// <summary>Kuyruktaki bekleyen tüm disk işlemlerinin tamamlanmasını bekler (testler için).</summary>
    internal void Flush()
    {
        if (_disposed)
        {
            return;
        }

        using var done = new ManualResetEventSlim(false);
        if (Enqueue(() => done.Set()))
        {
            done.Wait(TimeSpan.FromSeconds(5));
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settings.Changed -= OnSettingsChanged;
        _queue.CompleteAdding();
        _worker.Join(TimeSpan.FromSeconds(3));
        _queue.Dispose();
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        var maxItems = _settings.Current.MaxHistoryItems;
        Enqueue(() =>
        {
            List<HistoryEntry> removed;
            lock (_sync)
            {
                if (_entries.Count <= maxItems)
                {
                    return;
                }

                removed = _entries.Skip(maxItems).ToList();
                _entries.RemoveRange(maxItems, removed.Count);
            }

            DeleteFiles(removed);
            CleanupEmptyDirectories();
            SaveIndex();
            RaiseChanged();
        });
    }

    private bool Enqueue(Action work)
    {
        if (_disposed)
        {
            return false;
        }

        try
        {
            _queue.Add(work);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            return false;
        }
    }

    private static BitmapSource? LoadBitmap(string path, int decodeWidth)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            if (decodeWidth > 0)
            {
                bmp.DecodePixelWidth = decodeWidth;
            }

            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (Exception ex)
        {
            Log.Warn($"Geçmiş görüntüsü yüklenemedi: {path}", ex);
            return null;
        }
    }

    private void WorkerLoop()
    {
        foreach (var work in _queue.GetConsumingEnumerable())
        {
            try
            {
                work();
            }
            catch (Exception ex)
            {
                Log.Error("Geçmiş arşivi işlemi başarısız", ex);
            }
        }
    }

    private void LoadIndex()
    {
        try
        {
            CleanupEmptyDirectories();
            if (!File.Exists(_indexFile))
            {
                return;
            }

            var list = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(_indexFile), JsonOptions) ?? [];
            var valid = list.Where(e => !string.IsNullOrEmpty(e.Id) && File.Exists(GetImagePath(e)))
                .OrderByDescending(e => e.CreatedAt)
                .ToList();
            lock (_sync)
            {
                _entries.Clear();
                _entries.AddRange(valid);
            }

            RaiseChanged();
        }
        catch (Exception ex)
        {
            Log.Error("Geçmiş indeksi okunamadı", ex);
        }
    }

    private void SaveIndex()
    {
        HistoryEntry[] snapshot;
        lock (_sync)
        {
            snapshot = _entries.ToArray();
        }

        Directory.CreateDirectory(_historyDirectory);
        var temp = _indexFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(snapshot, JsonOptions));
        File.Move(temp, _indexFile, overwrite: true);
    }

    private void DeleteFiles(IEnumerable<HistoryEntry> entries)
    {
        var touchedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries)
        {
            var img = GetImagePath(e);
            var thumb = GetThumbnailPath(e);
            TryDelete(img);
            TryDelete(thumb);
            if (Path.GetDirectoryName(img) is { } imgDir)
            {
                touchedDirs.Add(imgDir);
            }

            if (Path.GetDirectoryName(thumb) is { } thumbDir)
            {
                touchedDirs.Add(thumbDir);
            }
        }

        foreach (var dir in touchedDirs)
        {
            TryDeleteDirectoryIfEmpty(dir);
        }
    }

    /// <summary>Geçmiş klasörü altındaki boş tarih klasörlerini (yyyy-MM) temizler.</summary>
    private void CleanupEmptyDirectories()
    {
        try
        {
            if (!Directory.Exists(_historyDirectory))
            {
                return;
            }

            foreach (var dir in Directory.EnumerateDirectories(_historyDirectory))
            {
                TryDeleteDirectoryIfEmpty(dir);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Boş geçmiş klasörleri taranamadı", ex);
        }
    }

    private void TryDeleteDirectoryIfEmpty(string dir)
    {
        try
        {
            var full = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var root = _historyDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase) ||
                !full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (Directory.Exists(full) && !Directory.EnumerateFileSystemEntries(full).Any())
            {
                Directory.Delete(full);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Boş klasör silinemedi: {dir}", ex);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Dosya silinemedi: {path}", ex);
        }
    }

    private void RaiseChanged() => _dispatcher.BeginInvoke(() => Changed?.Invoke(this, EventArgs.Empty));
}
