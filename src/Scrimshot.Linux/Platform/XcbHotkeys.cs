using System.Runtime.InteropServices;
using Scrimshot.Core;

namespace Scrimshot.Linux.Platform;

/// <summary>
/// X11 genel kısayolları: kök pencerede XCB ile tuş yakalama (xcb_grab_key). Hatalar eşzamanlı
/// denetlendiği için Xlib'in süreç genelindeki hata işleyicisine (Avalonia'nınkine) dokunmaz.
/// Wayland'de genel kısayol protokolü olmadığından kullanılmaz; orada masaüstü ayarlarından
/// <c>scrimshot --capture</c> komutuna kısayol atanır.
/// </summary>
public sealed class XcbHotkeys : IDisposable
{
    private const string LibXcb = "libxcb.so.1";
    private const byte KeyPress = 2;
    private const byte GrabModeAsync = 1;
    private const ushort ModLock = 2;
    private const ushort ModMod2 = 16; // NumLock
    private const ushort AnyModifier = 0x8000;
    private const ushort RelevantMods = 1 | 4 | 8 | 64; // Shift | Control | Mod1 (Alt) | Mod4 (Super)

    private readonly IntPtr _connection;
    private readonly uint _root;
    private readonly byte _minKeycode;
    private readonly byte _maxKeycode;
    private readonly object _sync = new();
    private readonly List<(byte Keycode, ushort Mods, string Id)> _grabs = new();
    private volatile bool _disposed;

    private XcbHotkeys(IntPtr connection, uint root, byte minKeycode, byte maxKeycode)
    {
        _connection = connection;
        _root = root;
        _minKeycode = minKeycode;
        _maxKeycode = maxKeycode;
        var thread = new Thread(EventLoop) { IsBackground = true, Name = "Scrimshot XCB kısayolları" };
        thread.Start();
    }

    /// <summary>Kayıtlı kısayola basıldığında (arka plan iş parçacığında) tetiklenir; değer kayıt kimliğidir.</summary>
    public event Action<string>? Pressed;

    public static XcbHotkeys? TryCreate()
    {
        if (!LinuxPaths.IsX11)
        {
            return null;
        }

        try
        {
            var c = xcb_connect(null, out var screenNumber);
            if (c == IntPtr.Zero || xcb_connection_has_error(c) != 0)
            {
                if (c != IntPtr.Zero)
                {
                    xcb_disconnect(c);
                }

                return null;
            }

            var setup = xcb_get_setup(c);
            var iterator = xcb_setup_roots_iterator(setup);
            for (var i = 0; i < screenNumber && iterator.rem > 0; i++)
            {
                xcb_screen_next(ref iterator);
            }

            var root = (uint)Marshal.ReadInt32(iterator.data); // xcb_screen_t.root ilk alandır
            var min = Marshal.ReadByte(setup, 34);
            var max = Marshal.ReadByte(setup, 35);
            return new XcbHotkeys(c, root, min, max);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Warn("libxcb yüklenemedi; genel kısayollar devre dışı", ex);
            return null;
        }
    }

    /// <summary>Tüm kısayolları bırakıp verilenleri yakalar. Yakalanamayanların metinlerini döndürür.</summary>
    public IReadOnlyList<string> SetHotkeys(IEnumerable<(string Id, LinuxHotkey Hotkey)> hotkeys)
    {
        var failed = new List<string>();
        lock (_sync)
        {
            xcb_ungrab_key(_connection, 0, _root, AnyModifier);
            _grabs.Clear();
            var mapping = ReadKeyboardMapping();

            foreach (var (id, hotkey) in hotkeys)
            {
                if (!mapping.TryGetValue(hotkey.Keysym, out var keycode))
                {
                    failed.Add(hotkey.ToString());
                    continue;
                }

                var mods = (ushort)hotkey.Modifiers;
                var ok = true;
                foreach (var extra in new ushort[] { 0, ModLock, ModMod2, ModLock | ModMod2 })
                {
                    var cookie = xcb_grab_key_checked(_connection, 1, _root, (ushort)(mods | extra), keycode, GrabModeAsync, GrabModeAsync);
                    var error = xcb_request_check(_connection, cookie);
                    if (error != IntPtr.Zero)
                    {
                        free(error);
                        ok = false;
                        break;
                    }
                }

                if (ok)
                {
                    _grabs.Add((keycode, mods, id));
                }
                else
                {
                    // Başka bir uygulama (çoğunlukla masaüstünün kendi ekran görüntüsü aracı) tutuyor.
                    foreach (var extra in new ushort[] { 0, ModLock, ModMod2, ModLock | ModMod2 })
                    {
                        xcb_ungrab_key(_connection, keycode, _root, (ushort)(mods | extra));
                    }

                    failed.Add(hotkey.ToString());
                }
            }

            xcb_flush(_connection);
        }

        return failed;
    }

    public void Dispose()
    {
        // Olay döngüsü xcb_wait_for_event içinde bekliyor; bağlantıyı kapatmak onu yarıştırabileceği
        // için yalnızca yakalamaları bırakıyoruz. Arka plan iş parçacığı süreçle birlikte biter.
        _disposed = true;
        lock (_sync)
        {
            xcb_ungrab_key(_connection, 0, _root, AnyModifier);
            xcb_flush(_connection);
            _grabs.Clear();
        }
    }

    private Dictionary<uint, byte> ReadKeyboardMapping()
    {
        var map = new Dictionary<uint, byte>();
        var count = (byte)(_maxKeycode - _minKeycode + 1);
        var cookie = xcb_get_keyboard_mapping(_connection, _minKeycode, count);
        var reply = xcb_get_keyboard_mapping_reply(_connection, cookie, IntPtr.Zero);
        if (reply == IntPtr.Zero)
        {
            return map;
        }

        try
        {
            var perKeycode = Marshal.ReadByte(reply, 1);
            var keysyms = xcb_get_keyboard_mapping_keysyms(reply);
            var length = xcb_get_keyboard_mapping_keysyms_length(reply);
            for (var i = 0; i < length; i++)
            {
                var sym = (uint)Marshal.ReadInt32(keysyms, i * 4);
                if (sym == 0)
                {
                    continue;
                }

                var keycode = (byte)(_minKeycode + i / Math.Max(1, (int)perKeycode));
                map.TryAdd(sym, keycode);

                // Büyük harf keysym'lerini de aynı tuşa eşle.
                if (sym is >= 'a' and <= 'z')
                {
                    map.TryAdd(sym - 32, keycode);
                }
            }
        }
        finally
        {
            free(reply);
        }

        return map;
    }

    private void EventLoop()
    {
        while (!_disposed)
        {
            var ev = xcb_wait_for_event(_connection);
            if (ev == IntPtr.Zero)
            {
                Log.Warn("XCB bağlantısı kapandı; genel kısayollar durdu.");
                return;
            }

            try
            {
                if ((Marshal.ReadByte(ev) & 0x7F) != KeyPress)
                {
                    continue;
                }

                var keycode = Marshal.ReadByte(ev, 1);
                var state = (ushort)(Marshal.ReadInt16(ev, 28) & RelevantMods);
                string? id = null;
                lock (_sync)
                {
                    foreach (var g in _grabs)
                    {
                        if (g.Keycode == keycode && g.Mods == state)
                        {
                            id = g.Id;
                            break;
                        }
                    }
                }

                if (id is not null)
                {
                    Pressed?.Invoke(id);
                }
            }
            finally
            {
                free(ev);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XcbScreenIterator
    {
        public IntPtr data;
        public int rem;
        public int index;
    }

    [DllImport(LibXcb)]
    private static extern IntPtr xcb_connect(string? displayName, out int screen);

    [DllImport(LibXcb)]
    private static extern int xcb_connection_has_error(IntPtr c);

    [DllImport(LibXcb)]
    private static extern void xcb_disconnect(IntPtr c);

    [DllImport(LibXcb)]
    private static extern IntPtr xcb_get_setup(IntPtr c);

    [DllImport(LibXcb)]
    private static extern XcbScreenIterator xcb_setup_roots_iterator(IntPtr setup);

    [DllImport(LibXcb)]
    private static extern void xcb_screen_next(ref XcbScreenIterator iterator);

    [DllImport(LibXcb)]
    private static extern uint xcb_grab_key_checked(IntPtr c, byte ownerEvents, uint grabWindow, ushort modifiers, byte key, byte pointerMode, byte keyboardMode);

    [DllImport(LibXcb)]
    private static extern uint xcb_ungrab_key(IntPtr c, byte key, uint grabWindow, ushort modifiers);

    [DllImport(LibXcb)]
    private static extern IntPtr xcb_request_check(IntPtr c, uint cookie);

    [DllImport(LibXcb)]
    private static extern int xcb_flush(IntPtr c);

    [DllImport(LibXcb)]
    private static extern uint xcb_get_keyboard_mapping(IntPtr c, byte firstKeycode, byte count);

    [DllImport(LibXcb)]
    private static extern IntPtr xcb_get_keyboard_mapping_reply(IntPtr c, uint cookie, IntPtr error);

    [DllImport(LibXcb)]
    private static extern IntPtr xcb_get_keyboard_mapping_keysyms(IntPtr reply);

    [DllImport(LibXcb)]
    private static extern int xcb_get_keyboard_mapping_keysyms_length(IntPtr reply);

    [DllImport(LibXcb)]
    private static extern IntPtr xcb_wait_for_event(IntPtr c);

    [DllImport("libc")]
    private static extern void free(IntPtr ptr);
}
