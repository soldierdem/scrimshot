using System.Windows.Media;
using System.Windows.Threading;
using Scrimshot.Core;
using Scrimshot.Models;
using Scrimshot.Services;
using Xunit;

namespace Scrimshot.Tests;

public class HistoryTests
{
    private static (string Root, SettingsService Settings, HistoryService History) CreateHarness(int maxItems = 300)
    {
        var root = Directory.CreateTempSubdirectory("scrimshot-history-test").FullName;
        var settingsPath = Path.Combine(root, "settings.json");
        var saveDir = Path.Combine(root, "saves");
        var historyDir = Path.Combine(root, "history");
        var settings = new SettingsService(settingsPath, saveDir);
        settings.Save(new AppSettings { EnableHistory = true, MaxHistoryItems = maxItems });
        var history = new HistoryService(settings, Dispatcher.CurrentDispatcher, historyDir);
        history.Flush();
        return (root, settings, history);
    }

    private static System.Windows.Media.Imaging.BitmapSource SampleImage(byte r = 200)
    {
        var px = new byte[16 * 16 * 4];
        for (var i = 0; i < px.Length; i += 4)
        {
            px[i] = 40;
            px[i + 1] = 80;
            px[i + 2] = r;
            px[i + 3] = 255;
        }

        return BitmapHelper.FromPixels(16, 16, px, PixelFormats.Bgr32);
    }

    [Fact]
    public void Delete_RemovesEmptyDateDirectory() => Sta.Run(() =>
    {
        var (root, _, history) = CreateHarness();
        try
        {
            var historyDir = Path.Combine(root, "history");
            history.Add(SampleImage(), HistoryAction.Copy);
            history.Flush();

            var entries = history.GetEntries();
            Assert.Single(entries);
            var monthDir = Path.GetDirectoryName(history.GetImagePath(entries[0]))!;
            Assert.True(Directory.Exists(monthDir));

            history.Delete(entries);
            history.Flush();

            Assert.Empty(history.GetEntries());
            Assert.False(Directory.Exists(monthDir));
            Assert.Empty(Directory.GetDirectories(historyDir));
        }
        finally
        {
            history.Dispose();
            Directory.Delete(root, recursive: true);
        }
    });

    [Fact]
    public void Delete_KeepsDateDirectoryWhileOtherEntriesRemain() => Sta.Run(() =>
    {
        var (root, _, history) = CreateHarness();
        try
        {
            history.Add(SampleImage(100), HistoryAction.Copy);
            history.Add(SampleImage(200), HistoryAction.Save);
            history.Flush();

            var entries = history.GetEntries();
            Assert.Equal(2, entries.Count);
            var monthDir = Path.GetDirectoryName(history.GetImagePath(entries[0]))!;

            history.Delete([entries[0]]);
            history.Flush();

            Assert.Single(history.GetEntries());
            Assert.True(Directory.Exists(monthDir));
            Assert.True(File.Exists(history.GetImagePath(entries[1])));

            history.Delete([entries[1]]);
            history.Flush();

            Assert.Empty(history.GetEntries());
            Assert.False(Directory.Exists(monthDir));
        }
        finally
        {
            history.Dispose();
            Directory.Delete(root, recursive: true);
        }
    });

    [Fact]
    public void Clear_RemovesAllEntriesAndOrphanedEmptyDateFolders() => Sta.Run(() =>
    {
        var (root, _, history) = CreateHarness();
        try
        {
            var historyDir = Path.Combine(root, "history");
            var staleEmptyDir = Path.Combine(historyDir, "2025-01");
            Directory.CreateDirectory(staleEmptyDir);

            history.Add(SampleImage(), HistoryAction.Pin);
            history.Flush();
            Assert.Single(history.GetEntries());

            history.Clear();
            history.Flush();

            Assert.Empty(history.GetEntries());
            Assert.False(Directory.Exists(staleEmptyDir));
            Assert.Empty(Directory.GetDirectories(historyDir));
        }
        finally
        {
            history.Dispose();
            Directory.Delete(root, recursive: true);
        }
    });

    [Fact]
    public void ReducingMaxHistoryItems_PrunesImmediately() => Sta.Run(() =>
    {
        var (root, settings, history) = CreateHarness(maxItems: 50);
        try
        {
            for (var i = 0; i < 12; i++)
            {
                history.Add(SampleImage((byte)(50 + i * 10)), HistoryAction.Copy);
            }

            history.Flush();
            Assert.Equal(12, history.GetEntries().Count);

            var updated = settings.Current.Clone();
            updated.MaxHistoryItems = 10;
            settings.Save(updated);
            history.Flush();

            Assert.Equal(10, history.GetEntries().Count);
        }
        finally
        {
            history.Dispose();
            Directory.Delete(root, recursive: true);
        }
    });

    [Fact]
    public void OperationsAfterDispose_DoNotThrow() => Sta.Run(() =>
    {
        var (root, _, history) = CreateHarness();
        try
        {
            var img = SampleImage();
            history.Dispose();
            history.Add(img, HistoryAction.Copy);
            history.Delete([]);
            history.Clear();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    });
}
