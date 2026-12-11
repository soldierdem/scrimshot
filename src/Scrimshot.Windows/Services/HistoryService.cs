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
    private readonly object _sync = new();
    private readonly List<HistoryEntry> _entries = new();
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _worker;

    public HistoryService(SettingsService settings, Dispatcher dispatcher)
    {
        _settings = settings;
        _dispatcher = dispatcher;
        _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "Scrimshot.History" };
        _worker.SetApartmentState(ApartmentState.STA);
        _worker.Start();
        _queue.Add(LoadIndex);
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

    public string GetImagePath(HistoryEntry entry) => Path.Combine(AppPaths.HistoryDirectory, entry.ImageFile);

    public string GetThumbnailPath(HistoryEntry entry) => Path.Combine(AppPaths.HistoryDirectory, entry.ThumbnailFile);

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

        _queue.Add(() =>
        {
            Directory.CreateDirectory(Path.Combine(AppPaths.HistoryDirectory, folder));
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

        _queue.Add(() =>
        {
            List<HistoryEntry> removed;
            lock (_sync)
            {
                removed = _entries.Where(e => ids.Contains(e.Id)).ToList();
                _entries.RemoveAll(e => ids.Contains(e.Id));
            }

            DeleteFiles(removed);
            SaveIndex();
            RaiseChanged();
        });
    }

    public void Clear() => Delete(GetEntries());

    /// <summary>Arşivdeki tam boyutlu görüntüyü yükler (dosyayı kilitlemez).</summary>
    public BitmapSource? LoadImage(HistoryEntry entry) => LoadBitmap(GetImagePath(entry), 0);

    public BitmapSource? LoadThumbnail(HistoryEntry entry, int decodeWidth) => LoadBitmap(GetThumbnailPath(entry), decodeWidth);

    public void Dispose()
    {
        _queue.CompleteAdding();
        _worker.Join(TimeSpan.FromSeconds(3));
        _queue.Dispose();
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
            if (!File.Exists(AppPaths.HistoryIndexFile))
            {
                return;
            }

            var list = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(AppPaths.HistoryIndexFile), JsonOptions) ?? [];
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

        Directory.CreateDirectory(AppPaths.HistoryDirectory);
        var temp = AppPaths.HistoryIndexFile + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(snapshot, JsonOptions));
        File.Move(temp, AppPaths.HistoryIndexFile, overwrite: true);
    }

    private void DeleteFiles(IEnumerable<HistoryEntry> entries)
    {
        foreach (var e in entries)
        {
            TryDelete(GetImagePath(e));
            TryDelete(GetThumbnailPath(e));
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
