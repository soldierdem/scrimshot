using System.Windows.Interop;
using Scrimshot.Core.Native;

namespace Scrimshot.Core;

/// <summary>
/// Görünmez, üst düzey yardımcı pencere. Genel kısayol (WM_HOTKEY) ve bildirim alanı
/// ikonunun geri çağrı mesajlarını alır. Mesaj-yalnız (HWND_MESSAGE) pencere yerine normal
/// gizli pencere kullanılır; böylece Explorer yeniden başladığında yayınlanan
/// "TaskbarCreated" mesajı da alınabilir.
/// </summary>
public sealed class MessageWindow : IDisposable
{
    private readonly HwndSource _source;

    public MessageWindow()
    {
        var parameters = new HwndSourceParameters("Scrimshot.MessageWindow")
        {
            Width = 0,
            Height = 0,
            PositionX = -32000,
            PositionY = -32000,
            WindowStyle = 0, // WS_OVERLAPPED, WS_VISIBLE yok → görünmez
            ExtendedWindowStyle = NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE,
        };
        _source = new HwndSource(parameters);
    }

    public IntPtr Handle => _source.Handle;

    public void AddHook(HwndSourceHook hook) => _source.AddHook(hook);

    public void RemoveHook(HwndSourceHook hook) => _source.RemoveHook(hook);

    public void Dispose() => _source.Dispose();
}
