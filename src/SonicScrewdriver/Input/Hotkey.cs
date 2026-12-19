namespace SonicScrewdriver.Input;

/// <summary>A key combination such as "Ctrl+Alt+F9": at least one modifier plus one named key.</summary>
public readonly record struct Hotkey(Modifiers Modifiers, int VirtualKey)
{
    /// <param name="allowBare">Also accept a key alone ("NumPad -"), but only one that does not type text (see <see cref="KeyNames.IsRemappable"/>).</param>
    public static bool TryParse(string? text, out Hotkey hotkey, bool allowBare = false)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length == 1 && allowBare && KeyNames.TryGetVirtualKey(parts[0], out var single) && KeyNames.IsRemappable(single))
        {
            hotkey = new Hotkey(Modifiers.None, single);
            return true;
        }
        if (parts.Length < 2 || !KeyNames.TryGetVirtualKey(parts[^1], out var vk)) return false;
        var mods = Modifiers.None;
        foreach (var part in parts[..^1])
        {
            var m = part.ToLowerInvariant() switch
            {
                "ctrl" => Modifiers.Ctrl,
                "alt" => Modifiers.Alt,
                "shift" => Modifiers.Shift,
                "win" => Modifiers.Win,
                _ => Modifiers.None,
            };
            if (m == Modifiers.None || (mods & m) != 0) return false;
            mods |= m;
        }
        hotkey = new Hotkey(mods, vk);
        return true;
    }

    /// <summary>"Ctrl+Alt+Shift+Win+Key", in that fixed order.</summary>
    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(Modifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(Modifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(Modifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(Modifiers.Win)) parts.Add("Win");
        parts.Add(KeyNames.NameOf(VirtualKey) ?? "?");
        return string.Join("+", parts);
    }
}
