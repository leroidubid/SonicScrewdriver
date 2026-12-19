using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SonicScrewdriver.Input;
using SonicScrewdriver.Localization;

namespace SonicScrewdriver.UI;

/// <summary>
/// Read-only box that records the next key press: a chord ("Ctrl+Alt+F9") or, when <see cref="Chord"/> is false,
/// a single remappable key ("F11"). Tab and Escape keep their normal meaning so the window stays usable.
/// </summary>
public sealed class KeyCaptureBox : TextBox
{
    private string? _value;

    public bool Chord { get; set; }

    /// <summary>In chord mode, also accepts a key that does not type text (F-keys, Pause, Insert, Home, End, Page keys, numpad) with no modifier.</summary>
    public bool AllowBare { get; set; }

    /// <summary>Key or chord name as stored in the settings; null when empty.</summary>
    public string? Value
    {
        get => _value;
        set { _value = value; ShowValue(); }
    }

    /// <summary>Extra check on a captured value: returns an error message, or null to accept it.</summary>
    public Func<string, string?>? Validator { get; set; }

    /// <summary>A pressed key was refused (the argument says why).</summary>
    public event Action<string>? Rejected;

    public KeyCaptureBox()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        IsUndoEnabled = false;
        Cursor = Cursors.Hand;
        VerticalContentAlignment = VerticalAlignment.Center;
        GotKeyboardFocus += (_, _) => Text = Loc.T("Press a key or a mouse button…");
        LostKeyboardFocus += (_, _) => ShowValue();
        ContextMenu = null;
    }

    private void ShowValue() => Text = _value ?? Loc.T("None");

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        if (key is Key.Tab or Key.Escape && (mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0) return;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt
            or Key.LWin or Key.RWin or Key.None or Key.DeadCharProcessed or Key.ImeProcessed)
            return; // wait for the real key
        var vk = KeyInterop.VirtualKeyFromKey(key);
        var name = KeyNames.NameOf(vk);
        if (Chord)
        {
            var m = Modifiers.None;
            if (mods.HasFlag(ModifierKeys.Control)) m |= Modifiers.Ctrl;
            if (mods.HasFlag(ModifierKeys.Alt)) m |= Modifiers.Alt;
            if (mods.HasFlag(ModifierKeys.Shift)) m |= Modifiers.Shift;
            if (mods.HasFlag(ModifierKeys.Windows)) m |= Modifiers.Win;
            if (name is null) Rejected?.Invoke(Loc.T("This key cannot be used in a shortcut."));
            else if (m == Modifiers.None && !(AllowBare && KeyNames.IsRemappable(vk)))
                Rejected?.Invoke(AllowBare
                    ? Loc.T("Hold Ctrl, Alt, Shift or Win with the key, or use a key that does not type (F1–F24, Pause, Insert...).")
                    : Loc.T("Hold at least one of Ctrl, Alt, Shift or Win with the key."));
            else
            {
                var chord = new Hotkey(m, vk).ToString();
                if (Validator?.Invoke(chord) is { } error) Rejected?.Invoke(error);
                else Accept(chord);
            }
        }
        else if (name is null || !KeyNames.IsRemappable(vk))
            Rejected?.Invoke(Loc.T("Typing keys are not allowed: use F1–F24, Pause, Insert, Home, End, Page Up/Down or a numpad key."));
        else if (Validator?.Invoke(name) is { } error) Rejected?.Invoke(error);
        else Accept(name);
    }

    /// <summary>The middle and side mouse buttons are shortcut keys too ("Mouse4", "Ctrl+MouseMiddle"); the left and right buttons never are.</summary>
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (!IsKeyboardFocusWithin) return; // the click that focuses the box is not a shortcut
        var vk = e.ChangedButton switch
        {
            MouseButton.Middle => 0x04,
            MouseButton.XButton1 => 0x05,
            MouseButton.XButton2 => 0x06,
            _ => 0,
        };
        if (vk == 0) return;
        e.Handled = true;
        var mods = Keyboard.Modifiers;
        var m = Modifiers.None;
        if (mods.HasFlag(ModifierKeys.Control)) m |= Modifiers.Ctrl;
        if (mods.HasFlag(ModifierKeys.Alt)) m |= Modifiers.Alt;
        if (mods.HasFlag(ModifierKeys.Shift)) m |= Modifiers.Shift;
        if (mods.HasFlag(ModifierKeys.Windows)) m |= Modifiers.Win;
        if (!Chord) { Rejected?.Invoke(Loc.T("Typing keys are not allowed: use F1–F24, Pause, Insert, Home, End, Page Up/Down or a numpad key.")); return; }
        if (m == Modifiers.None && !AllowBare)
        {
            Rejected?.Invoke(Loc.T("Hold at least one of Ctrl, Alt, Shift or Win with the key."));
            return;
        }
        var chord = new Hotkey(m, vk).ToString();
        if (Validator?.Invoke(chord) is { } error) Rejected?.Invoke(error);
        else Accept(chord);
    }

    private void Accept(string value)
    {
        _value = value;
        Rejected?.Invoke(""); // clears a previous message
        Keyboard.ClearFocus();
        ShowValue();
    }
}
