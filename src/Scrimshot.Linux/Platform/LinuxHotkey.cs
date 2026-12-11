using Avalonia.Input;

namespace Scrimshot.Linux.Platform;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Shift = 1,
    Control = 4,
    Alt = 8,
    Super = 64,
}

/// <summary>
/// Kısayol metni (Windows sürümüyle aynı biçim): "PrintScreen", "Ctrl+Alt+Shift+S", "Win+F12".
/// X11 keysym karşılığını ve Avalonia tuşundan metne dönüşümü sağlar.
/// </summary>
public readonly record struct LinuxHotkey(HotkeyModifiers Modifiers, string Key, uint Keysym)
{
    public static bool TryParse(string? text, out LinuxHotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var mods = HotkeyModifiers.None;
        string? key = null;
        uint keysym = 0;
        foreach (var part in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control":
                    mods |= HotkeyModifiers.Control;
                    continue;
                case "alt":
                    mods |= HotkeyModifiers.Alt;
                    continue;
                case "shift":
                    mods |= HotkeyModifiers.Shift;
                    continue;
                case "win" or "super" or "meta":
                    mods |= HotkeyModifiers.Super;
                    continue;
            }

            if (key is not null || !TryKeysym(part, out keysym, out key))
            {
                return false;
            }
        }

        if (key is null)
        {
            return false;
        }

        hotkey = new LinuxHotkey(mods, key, keysym);
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Super))
        {
            parts.Add("Win");
        }

        parts.Add(Key);
        return string.Join('+', parts);
    }

    /// <summary>Ayarlar penceresinde basılan tuştan kısayol metni üretir; desteklenmeyen tuşta null.</summary>
    public static string? FromAvalonia(Key key, KeyModifiers modifiers)
    {
        var name = key switch
        {
            >= Avalonia.Input.Key.A and <= Avalonia.Input.Key.Z => key.ToString(),
            >= Avalonia.Input.Key.D0 and <= Avalonia.Input.Key.D9 => ((int)(key - Avalonia.Input.Key.D0)).ToString(),
            >= Avalonia.Input.Key.F1 and <= Avalonia.Input.Key.F24 => key.ToString(),
            Avalonia.Input.Key.PrintScreen => "PrintScreen",
            Avalonia.Input.Key.Insert => "Insert",
            Avalonia.Input.Key.Delete => "Delete",
            Avalonia.Input.Key.Home => "Home",
            Avalonia.Input.Key.End => "End",
            Avalonia.Input.Key.PageUp => "PageUp",
            Avalonia.Input.Key.PageDown => "PageDown",
            Avalonia.Input.Key.Pause => "Pause",
            Avalonia.Input.Key.Scroll => "ScrollLock",
            Avalonia.Input.Key.Space => "Space",
            _ => null,
        };
        if (name is null)
        {
            return null;
        }

        var mods = HotkeyModifiers.None;
        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            mods |= HotkeyModifiers.Control;
        }

        if (modifiers.HasFlag(KeyModifiers.Alt))
        {
            mods |= HotkeyModifiers.Alt;
        }

        if (modifiers.HasFlag(KeyModifiers.Shift))
        {
            mods |= HotkeyModifiers.Shift;
        }

        if (modifiers.HasFlag(KeyModifiers.Meta))
        {
            mods |= HotkeyModifiers.Super;
        }

        // Harf/rakam tek başına genel kısayol olamaz (yazmayı engeller).
        if (mods == HotkeyModifiers.None && (name.Length == 1 || name == "Space"))
        {
            return null;
        }

        return TryParse(new LinuxHotkey(mods, name, 0).ToString(), out var parsed) ? parsed.ToString() : null;
    }

    private static bool TryKeysym(string name, out uint keysym, out string canonical)
    {
        canonical = name;
        keysym = 0;
        if (name.Length == 1 && char.IsAsciiLetter(name[0]))
        {
            canonical = name.ToUpperInvariant();
            keysym = (uint)char.ToLowerInvariant(name[0]); // XK_a … XK_z
            return true;
        }

        if (name.Length == 1 && char.IsAsciiDigit(name[0]))
        {
            keysym = name[0]; // XK_0 … XK_9
            return true;
        }

        if ((name[0] is 'F' or 'f') && int.TryParse(name.AsSpan(1), out var fn) && fn is >= 1 and <= 24)
        {
            canonical = "F" + fn;
            keysym = 0xFFBE + (uint)(fn - 1); // XK_F1
            return true;
        }

        (canonical, keysym) = name.ToLowerInvariant() switch
        {
            "printscreen" or "print" or "prtsc" or "snapshot" => ("PrintScreen", 0xFF61u),
            "insert" => ("Insert", 0xFF63u),
            "delete" => ("Delete", 0xFFFFu),
            "home" => ("Home", 0xFF50u),
            "end" => ("End", 0xFF57u),
            "pageup" => ("PageUp", 0xFF55u),
            "pagedown" => ("PageDown", 0xFF56u),
            "pause" => ("Pause", 0xFF13u),
            "scrolllock" or "scroll" => ("ScrollLock", 0xFF14u),
            "space" => ("Space", 0x20u),
            _ => (name, 0u),
        };
        return keysym != 0;
    }
}
