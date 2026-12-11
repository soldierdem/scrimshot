using System.Windows.Input;
using Scrimshot.Core.Native;

namespace Scrimshot.Models;

/// <summary>
/// Genel kısayol tanımı. Metin biçimi: <c>"PrintScreen"</c>, <c>"Ctrl+Alt+Shift+S"</c>, <c>"Win+F12"</c>.
/// </summary>
public readonly record struct HotkeyGesture(ModifierKeys Modifiers, Key Key)
{
    public uint NativeModifiers
    {
        get
        {
            uint mods = 0;
            if (Modifiers.HasFlag(ModifierKeys.Alt))
            {
                mods |= NativeMethods.MOD_ALT;
            }

            if (Modifiers.HasFlag(ModifierKeys.Control))
            {
                mods |= NativeMethods.MOD_CONTROL;
            }

            if (Modifiers.HasFlag(ModifierKeys.Shift))
            {
                mods |= NativeMethods.MOD_SHIFT;
            }

            if (Modifiers.HasFlag(ModifierKeys.Windows))
            {
                mods |= NativeMethods.MOD_WIN;
            }

            return mods;
        }
    }

    public uint VirtualKey => (uint)KeyInterop.VirtualKeyFromKey(Key);

    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var modifiers = ModifierKeys.None;
        var key = Key.None;

        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (TryParseModifier(raw, out var mod))
            {
                modifiers |= mod;
                continue;
            }

            if (key != Key.None || !TryParseKey(raw, out key))
            {
                return false;
            }
        }

        if (key == Key.None)
        {
            return false;
        }

        gesture = new HotkeyGesture(modifiers, key);
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(ModifierKeys.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(ModifierKeys.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(ModifierKeys.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(ModifierKeys.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(KeyToDisplay(Key));
        return string.Join("+", parts);
    }

    private static bool TryParseModifier(string s, out ModifierKeys mod)
    {
        mod = s.ToLowerInvariant() switch
        {
            "ctrl" or "control" or "ctl" => ModifierKeys.Control,
            "alt" => ModifierKeys.Alt,
            "shift" => ModifierKeys.Shift,
            "win" or "windows" or "meta" => ModifierKeys.Windows,
            _ => ModifierKeys.None,
        };
        return mod != ModifierKeys.None;
    }

    private static bool TryParseKey(string s, out Key key)
    {
        switch (s.ToLowerInvariant())
        {
            case "printscreen":
            case "prtsc":
            case "prtscn":
            case "prtscr":
            case "print":
            case "snapshot":
                key = Key.PrintScreen;
                return true;
        }

        // "1" → D1
        if (s.Length == 1 && char.IsAsciiDigit(s[0]))
        {
            key = Key.D0 + (s[0] - '0');
            return true;
        }

        if (Enum.TryParse(s, ignoreCase: true, out key) && Enum.IsDefined(key) &&
            key is not (Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
                Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System))
        {
            return true;
        }

        key = Key.None;
        return false;
    }

    private static string KeyToDisplay(Key key) => key switch
    {
        Key.PrintScreen => "PrtSc",
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        _ => key.ToString(),
    };
}
