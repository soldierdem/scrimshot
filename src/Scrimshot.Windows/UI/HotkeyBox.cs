using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Scrimshot.Models;

namespace Scrimshot.UI;

/// <summary>Odaktayken basılan tuş kombinasyonunu kaydeden kısayol kutusu. Delete/Backspace temizler.</summary>
public sealed class HotkeyBox : TextBox
{
    public static readonly DependencyProperty GestureTextProperty = DependencyProperty.Register(
        nameof(GestureText), typeof(string), typeof(HotkeyBox),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnGestureTextChanged));

    public HotkeyBox()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        IsUndoEnabled = false;
        Cursor = Cursors.Hand;
        ToolTip = "Tıklayın ve yeni kısayola basın. Silmek için Delete.";
        UpdateDisplay();
    }

    /// <summary>"Ctrl+Alt+Shift+S" biçiminde kısayol metni (boş = devre dışı).</summary>
    public string GestureText
    {
        get => (string)GetValue(GestureTextProperty);
        set => SetValue(GestureTextProperty, value);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };

        e.Handled = true;
        if (key is Key.Tab)
        {
            e.Handled = false; // odak gezintisine izin ver
            return;
        }

        if (key is Key.Delete or Key.Back or Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (key != Key.Escape)
            {
                GestureText = string.Empty;
            }

            return;
        }

        TryCapture(key);
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        // PrintScreen yalnızca KeyUp olarak gelir.
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.PrintScreen)
        {
            TryCapture(key);
            e.Handled = true;
        }
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        Text = "Kısayola basın…";
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        UpdateDisplay();
    }

    private void TryCapture(Key key)
    {
        if (!IsAllowedHotkey(Keyboard.Modifiers, key))
        {
            return;
        }

        var gesture = new HotkeyGesture(Keyboard.Modifiers, key);
        if (HotkeyGesture.TryParse(gesture.ToString(), out var parsed))
        {
            GestureText = parsed.ToString();
            UpdateDisplay();
        }
    }

    /// <summary>
    /// Tek başına yazma/gezinme tuşlarının (A-Z, 0-9, Enter, Space vb.) yanlışlıkla genel kısayol
    /// yapılmasını engeller; PrintScreen ve işlev tuşları değiştiricisiz kullanılabilir.
    /// </summary>
    internal static bool IsAllowedHotkey(ModifierKeys mods, Key key)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.None or Key.System)
        {
            return false;
        }

        var hasPrimaryModifier = mods.HasFlag(ModifierKeys.Control) ||
                                 mods.HasFlag(ModifierKeys.Alt) ||
                                 mods.HasFlag(ModifierKeys.Windows);
        if (hasPrimaryModifier)
        {
            return true;
        }

        return key is Key.PrintScreen or Key.Pause or Key.Scroll or Key.Insert or Key.Home or Key.End or Key.PageUp or Key.PageDown
            || (key >= Key.F1 && key <= Key.F24);
    }

    private static void OnGestureTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((HotkeyBox)d).UpdateDisplay();

    private void UpdateDisplay()
    {
        if (IsKeyboardFocused)
        {
            Text = string.IsNullOrEmpty(GestureText) ? "Kısayola basın…" : GestureText;
            return;
        }

        Text = string.IsNullOrEmpty(GestureText) ? "(devre dışı)" : GestureText;
    }
}
