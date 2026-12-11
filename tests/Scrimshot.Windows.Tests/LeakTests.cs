using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Scrimshot.Core;
using Scrimshot.Models;
using Scrimshot.Services;
using Scrimshot.UI.Annotations;
using Xunit;

namespace Scrimshot.Tests;

/// <summary>Tekrarlanan yakalama/kırpma/kodlama döngülerinde GDI ve bellek sızıntısı denetimi.</summary>
public class LeakTests
{
    private const uint GR_GDIOBJECTS = 0;
    private const int Cycles = 30;

    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);

    [Fact]
    public void RepeatedCaptures_DoNotLeakGdiObjectsOrMemory() => Sta.Run(() =>
    {
        var process = Process.GetCurrentProcess();

        // Isınma (JIT, ilk tahsisler)
        for (var i = 0; i < 3; i++)
        {
            RunCycle();
        }

        Settle();
        var gdiBefore = GetGuiResources(process.Handle, GR_GDIOBJECTS);
        var managedBefore = GC.GetTotalMemory(forceFullCollection: true);

        uint peak = 0;
        for (var i = 0; i < Cycles; i++)
        {
            RunCycle();
            peak = Math.Max(peak, GetGuiResources(process.Handle, GR_GDIOBJECTS));
        }

        Settle();
        var gdiAfter = GetGuiResources(process.Handle, GR_GDIOBJECTS);
        var managedAfter = GC.GetTotalMemory(forceFullCollection: true);

        // RenderTargetBitmap GDI kaynaklarını sonlandırıcıyla bırakır: tepe değer sınırlı kalmalı
        // (doğrusal büyüme = sızıntı) ve temizlikten sonra başlangıç seviyesine dönmeli.
        Assert.True(peak < gdiBefore + Cycles, $"GDI nesneleri doğrusal büyüyor: tepe {peak}, başlangıç {gdiBefore}");
        // Döngü başına tek bir sızıntı bile +{Cycles} verir; ortam kaynaklı tek seferlik ilklendirmeler bunun çok altında kalır.
        Assert.True(gdiAfter < gdiBefore + Cycles / 2, $"GDI nesneleri temizlenmedi: {gdiBefore} → {gdiAfter}");
        Assert.True(managedAfter - managedBefore < 8 * 1024 * 1024,
            $"Yönetilen bellek büyüdü: {managedBefore / 1024} KB → {managedAfter / 1024} KB");
    });

    /// <summary>Uygulamadaki gibi: çöp toplama + dispatcher kuyruğunu boşaltma.</summary>
    private static void Settle()
    {
        for (var i = 0; i < 3; i++)
        {
            MemoryHelper.TrimNow();
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
        }
    }

    private static void RunCycle()
    {
        var capture = ScreenCaptureService.CaptureVirtualScreen();
        var sel = new PixelRect(0, 0, Math.Min(800, capture.LocalBounds.Width), Math.Min(600, capture.LocalBounds.Height));
        var image = AnnotationRenderer.Render(capture.Image, sel,
            [new RectangleAnnotation(System.Windows.Media.Colors.Red, 4, new System.Windows.Point(10, 10)) { Rect = new System.Windows.Rect(10, 10, 100, 50) }]);
        _ = BitmapHelper.EncodePng(image);
        using var dib = BitmapHelper.CreateDibStream(image);
    }
}
