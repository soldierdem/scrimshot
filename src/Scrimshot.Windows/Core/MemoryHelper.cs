using System.Runtime;
using System.Windows.Threading;
using Scrimshot.Core.Native;

namespace Scrimshot.Core;

/// <summary>
/// Büyük ekran görüntüleri serbest bırakıldıktan sonra belleği işletim sistemine geri verir.
/// Yakalama ekranı kapandığında çağrılır; uygulama boştayken çalışır.
/// </summary>
public static class MemoryHelper
{
    private static DispatcherOperation? _pending;

    public static void ScheduleTrim(Dispatcher dispatcher)
    {
        if (_pending is { Status: DispatcherOperationStatus.Pending })
        {
            return;
        }

        _pending = dispatcher.BeginInvoke(TrimNow, DispatcherPriority.ApplicationIdle);
    }

    public static void TrimNow()
    {
        try
        {
            // WPF bitmap'leri yerel (WIC) bellek tutar; sonlandırıcılar çalışınca serbest kalır.
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

            // Çalışma kümesini küçült: arka planda Görev Yöneticisi'nde düşük RAM.
            NativeMethods.SetProcessWorkingSetSize(NativeMethods.GetCurrentProcess(), -1, -1);
        }
        catch (Exception ex)
        {
            Log.Warn("Bellek temizliği başarısız", ex);
        }
    }
}
