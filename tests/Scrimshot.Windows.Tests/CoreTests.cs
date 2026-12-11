using System.Windows;
using System.Windows.Input;
using Scrimshot.Core;
using Scrimshot.Models;
using Scrimshot.Services;
using Xunit;

namespace Scrimshot.Tests;

public class PixelRectTests
{
    [Fact]
    public void FromEdges_NormalizesReversedDrag()
    {
        var r = PixelRect.FromEdges(300, 200, 100, 50);
        Assert.Equal(new PixelRect(100, 50, 200, 150), r);
    }

    [Fact]
    public void ClampInside_KeepsSizeAndMovesInside()
    {
        var bounds = new PixelRect(0, 0, 1920, 1080);
        var r = new PixelRect(1800, -40, 300, 200).ClampInside(bounds);
        Assert.Equal(new PixelRect(1620, 0, 300, 200), r);
    }

    [Fact]
    public void ClampInside_WorksWithNegativeMonitorCoordinates()
    {
        var bounds = new PixelRect(-2560, 0, 4480, 1440);
        var r = new PixelRect(-2600, 10, 100, 100).ClampInside(bounds);
        Assert.Equal(-2560, r.X);
    }

    [Fact]
    public void Intersect_ReturnsEmptyWhenDisjoint()
    {
        Assert.True(new PixelRect(0, 0, 10, 10).Intersect(new PixelRect(20, 20, 5, 5)).IsEmpty);
        Assert.Equal(new PixelRect(5, 5, 5, 5), new PixelRect(0, 0, 10, 10).Intersect(new PixelRect(5, 5, 10, 10)));
    }
}

public class HotkeyGestureTests
{
    [Theory]
    [InlineData("PrintScreen", ModifierKeys.None, Key.PrintScreen, "PrtSc")]
    [InlineData("prtsc", ModifierKeys.None, Key.PrintScreen, "PrtSc")]
    [InlineData("Ctrl+Alt+Shift+S", ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.S, "Ctrl+Alt+Shift+S")]
    [InlineData("ctrl + shift + 1", ModifierKeys.Control | ModifierKeys.Shift, Key.D1, "Ctrl+Shift+1")]
    [InlineData("Win+F12", ModifierKeys.Windows, Key.F12, "Win+F12")]
    public void TryParse_ParsesAndFormats(string text, ModifierKeys mods, Key key, string display)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var g));
        Assert.Equal(mods, g.Modifiers);
        Assert.Equal(key, g.Key);
        Assert.Equal(display, g.ToString());
        Assert.True(HotkeyGesture.TryParse(g.ToString(), out var again));
        Assert.Equal(g, again);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Ctrl+S+D")]
    [InlineData("Hyper+Q")]
    public void TryParse_RejectsInvalid(string text) => Assert.False(HotkeyGesture.TryParse(text, out _));

    [Fact]
    public void NativeModifiers_MapToWin32Flags()
    {
        HotkeyGesture.TryParse("Ctrl+Alt+Shift+S", out var g);
        Assert.Equal(0x1u | 0x2u | 0x4u, g.NativeModifiers);
        Assert.Equal((uint)'S', g.VirtualKey);
    }

    [Theory]
    [InlineData(ModifierKeys.None, Key.PrintScreen, true)]
    [InlineData(ModifierKeys.None, Key.F9, true)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Shift, Key.S, true)]
    [InlineData(ModifierKeys.Alt, Key.Enter, true)]
    [InlineData(ModifierKeys.None, Key.Enter, false)]
    [InlineData(ModifierKeys.None, Key.Space, false)]
    [InlineData(ModifierKeys.None, Key.A, false)]
    [InlineData(ModifierKeys.Shift, Key.A, false)]
    [InlineData(ModifierKeys.Control, Key.LeftCtrl, false)]
    public void HotkeyBox_AllowsOnlySafeGlobalHotkeys(ModifierKeys mods, Key key, bool expected) =>
        Assert.Equal(expected, Scrimshot.UI.HotkeyBox.IsAllowedHotkey(mods, key));
}

public class PlacementHelperTests
{
    private static readonly Rect Monitor = new(0, 0, 1920, 1080);

    [Fact]
    public void PlacesBelowEndWhenThereIsRoom()
    {
        var p = PlacementHelper.Place(new Rect(100, 100, 400, 300), new Size(200, 40), Monitor, 6,
            PlacementSlot.BelowEnd, PlacementSlot.AboveEnd);
        Assert.Equal(new Point(300, 406), p);
    }

    [Fact]
    public void FlipsAboveWhenSelectionTouchesBottom()
    {
        var p = PlacementHelper.Place(new Rect(100, 700, 400, 370), new Size(200, 40), Monitor, 6,
            PlacementSlot.BelowEnd, PlacementSlot.AboveEnd);
        Assert.Equal(new Point(300, 654), p);
    }

    [Fact]
    public void FallsBackInsideForFullScreenSelection()
    {
        var p = PlacementHelper.Place(new Rect(0, 0, 1920, 1080), new Size(200, 40), Monitor, 6,
            PlacementSlot.BelowEnd, PlacementSlot.AboveEnd, PlacementSlot.InsideBottomEnd);
        Assert.Equal(new Point(1714, 1034), p);
    }

    [Fact]
    public void ClampsWhenNothingFits()
    {
        var p = PlacementHelper.Place(new Rect(1900, 1060, 10, 10), new Size(200, 40), Monitor, 6, PlacementSlot.BelowStart);
        Assert.True(p.X + 200 <= 1920 && p.Y + 40 <= 1080);
    }
}

public class FileNameTests
{
    [Fact]
    public void ReplacesTokens()
    {
        var name = ImageExportService.BuildFileName("Shot_{date}_{time}_{width}x{height}", 1280, 720, new DateTime(2026, 12, 11, 9, 5, 7));
        Assert.Equal("Shot_2026-12-11_09-05-07_1280x720", name);
    }

    [Fact]
    public void SanitizesInvalidCharacters()
    {
        var name = ImageExportService.BuildFileName("a:b/c*?{date}", 1, 1, new DateTime(2026, 1, 2));
        Assert.DoesNotContain(':', name);
        Assert.DoesNotContain('/', name);
        Assert.DoesNotContain('*', name);
    }

    [Fact]
    public void CounterSkipsExistingFiles()
    {
        var dir = Directory.CreateTempSubdirectory("scrimshot-test").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(dir, "img_001.png"), []);
            File.WriteAllBytes(Path.Combine(dir, "img_002.png"), []);
            var name = ImageExportService.BuildFileName("img_{counter}", 1, 1, DateTime.Now, dir, ".png");
            Assert.Equal("img_003", name);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SettingsNormalizeClampsValues()
    {
        var s = new AppSettings { JpegQuality = 400, MaxHistoryItems = 1, OcrLanguage = "XX", FileNameTemplate = " " }.Normalize(@"C:\x");
        Assert.Equal(100, s.JpegQuality);
        Assert.Equal(10, s.MaxHistoryItems);
        Assert.Equal("auto", s.OcrLanguage);
        Assert.Equal(AppSettings.DefaultFileNameTemplate, s.FileNameTemplate);
        Assert.Equal(@"C:\x", s.SaveDirectory);
    }
}
