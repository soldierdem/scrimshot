using System.Runtime.InteropServices;
using Scrimshot.Core;
using Scrimshot.Core.Native;
using Scrimshot.Models;

namespace Scrimshot.Services;

/// <summary>RegisterHotKey tabanlı sistem genelinde kısayol yönetimi.</summary>
public sealed class HotkeyService : IDisposable
{
    public const int CaptureId = 1;
    public const int CaptureAlternativeId = 2;

    private readonly MessageWindow _window;
    private readonly Dictionary<int, HotkeyGesture> _registered = new();
    private bool _suspended;

    public HotkeyService(MessageWindow window)
    {
        _window = window;
        _window.AddHook(WndProc);
    }

    /// <summary>Kayıtlı bir kısayola basıldığında kısayol kimliğiyle tetiklenir.</summary>
    public event Action<int>? Pressed;

    /// <summary>Kısayolu kaydeder. Başarısızsa (başka uygulama kullanıyorsa) false döner.</summary>
    public bool Register(int id, HotkeyGesture gesture)
    {
        Unregister(id);
        if (_suspended)
        {
            _registered[id] = gesture;
            return true;
        }

        if (NativeMethods.RegisterHotKey(_window.Handle, id, gesture.NativeModifiers | NativeMethods.MOD_NOREPEAT, gesture.VirtualKey))
        {
            _registered[id] = gesture;
            return true;
        }

        Log.Warn($"Kısayol kaydedilemedi: {gesture} (Win32 hata {Marshal.GetLastWin32Error()})");
        return false;
    }

    public void Unregister(int id)
    {
        if (_registered.Remove(id) && !_suspended)
        {
            NativeMethods.UnregisterHotKey(_window.Handle, id);
        }
    }

    public void UnregisterAll()
    {
        foreach (var id in _registered.Keys.ToArray())
        {
            Unregister(id);
        }
    }

    /// <summary>Kısayol kaydedici kutusu odaktayken kısayolları geçici olarak bırakır.</summary>
    public void Suspend()
    {
        if (_suspended)
        {
            return;
        }

        foreach (var id in _registered.Keys)
        {
            NativeMethods.UnregisterHotKey(_window.Handle, id);
        }

        _suspended = true;
    }

    public void Resume()
    {
        if (!_suspended)
        {
            return;
        }

        _suspended = false;
        foreach (var (id, gesture) in _registered.ToArray())
        {
            if (!NativeMethods.RegisterHotKey(_window.Handle, id, gesture.NativeModifiers | NativeMethods.MOD_NOREPEAT, gesture.VirtualKey))
            {
                _registered.Remove(id);
                Log.Warn($"Kısayol yeniden kaydedilemedi: {gesture}");
            }
        }
    }

    public void Dispose()
    {
        UnregisterAll();
        _window.RemoveHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && !_suspended)
        {
            var id = wParam.ToInt32();
            if (_registered.ContainsKey(id))
            {
                handled = true;
                Pressed?.Invoke(id);
            }
        }

        return IntPtr.Zero;
    }
}
