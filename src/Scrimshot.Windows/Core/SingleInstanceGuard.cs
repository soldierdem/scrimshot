using Scrimshot.Core.Native;

namespace Scrimshot.Core;

/// <summary>
/// Tek örnek garantisi. İkinci kez başlatılan örnek, ilk örneğe "yakalama başlat"
/// sinyali gönderir (ör. masaüstü kısayoluna tekrar tıklamak ekran yakalamayı açar).
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private const string MutexName = @"Local\Scrimshot.SingleInstance.6F1C2B7E";
    private const string EventName = @"Local\Scrimshot.Activate.6F1C2B7E";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle? _activateEvent;
    private readonly RegisteredWaitHandle? _waitRegistration;

    public SingleInstanceGuard()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        IsFirstInstance = createdNew;

        if (IsFirstInstance)
        {
            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
            _waitRegistration = ThreadPool.RegisterWaitForSingleObject(
                _activateEvent, (_, _) => ActivationRequested?.Invoke(), null, Timeout.Infinite, executeOnlyOnce: false);
        }
    }

    public bool IsFirstInstance { get; }

    /// <summary>İkinci örnek başlatıldığında (iş parçacığı havuzunda) tetiklenir.</summary>
    public event Action? ActivationRequested;

    public void SignalFirstInstance()
    {
        try
        {
            // Çalışan örneğin yakalama penceresini öne getirebilmesine izin ver.
            NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
            if (EventWaitHandle.TryOpenExisting(EventName, out var handle))
            {
                using (handle)
                {
                    handle.Set();
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Çalışan örneğe sinyal gönderilemedi", ex);
        }
    }

    public void Dispose()
    {
        _waitRegistration?.Unregister(null);
        _activateEvent?.Dispose();
        if (IsFirstInstance)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Mutex farklı bir iş parçacığından bırakılmaya çalışıldıysa yok say.
            }
        }

        _mutex.Dispose();
    }
}
