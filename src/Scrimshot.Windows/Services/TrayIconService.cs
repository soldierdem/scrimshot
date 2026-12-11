using System.Runtime.InteropServices;
using Scrimshot.Core;
using Scrimshot.Core.Native;

namespace Scrimshot.Services;

/// <summary>
/// Shell_NotifyIcon ile doğrudan bildirim alanı ikonu. WinForms bağımlılığı olmadan çalışır,
/// Explorer yeniden başlatılırsa ikonu otomatik geri ekler.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private const uint IconId = 1;
    private static readonly int CallbackMessage = NativeMethods.WM_APP + 1;
    private static readonly int TaskbarCreatedMessage = NativeMethods.RegisterWindowMessage("TaskbarCreated");

    private readonly MessageWindow _window;
    private IntPtr _hIcon;
    private string _tooltip;
    private bool _added;

    public TrayIconService(MessageWindow window, string tooltip)
    {
        _window = window;
        _tooltip = tooltip;
        var size = Math.Max(16, NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSMICON));
        _hIcon = IconLoader.CreateIconHandle(size);
        _window.AddHook(WndProc);
    }

    public event EventHandler? LeftClick;

    public event EventHandler? RightClick;

    public void Show()
    {
        var data = CreateData(NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP | NativeMethods.NIF_SHOWTIP);
        _added = NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_ADD, ref data);
        if (!_added)
        {
            Log.Warn($"Bildirim alanı ikonu eklenemedi (hata {Marshal.GetLastWin32Error()}).");
        }
    }

    public void SetTooltip(string tooltip)
    {
        _tooltip = tooltip;
        if (_added)
        {
            var data = CreateData(NativeMethods.NIF_TIP | NativeMethods.NIF_SHOWTIP);
            NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_MODIFY, ref data);
        }
    }

    public void Dispose()
    {
        if (_added)
        {
            var data = CreateData(0);
            NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_DELETE, ref data);
            _added = false;
        }

        _window.RemoveHook(WndProc);
        if (_hIcon != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
        }
    }

    private NativeMethods.NOTIFYICONDATA CreateData(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NativeMethods.NOTIFYICONDATA>(),
        hWnd = _window.Handle,
        uID = IconId,
        uFlags = flags,
        uCallbackMessage = (uint)CallbackMessage,
        hIcon = _hIcon,
        szTip = _tooltip.Length > 127 ? _tooltip[..127] : _tooltip,
        szInfo = string.Empty,
        szInfoTitle = string.Empty,
    };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == CallbackMessage)
        {
            switch ((int)(lParam.ToInt64() & 0xFFFF))
            {
                case NativeMethods.WM_LBUTTONUP:
                    LeftClick?.Invoke(this, EventArgs.Empty);
                    break;
                case NativeMethods.WM_RBUTTONUP:
                case NativeMethods.WM_CONTEXTMENU:
                    RightClick?.Invoke(this, EventArgs.Empty);
                    break;
            }

            handled = true;
        }
        else if (msg == TaskbarCreatedMessage && TaskbarCreatedMessage != 0)
        {
            _added = false;
            Show();
        }

        return IntPtr.Zero;
    }
}
