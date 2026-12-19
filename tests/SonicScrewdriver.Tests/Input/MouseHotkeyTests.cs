using SonicScrewdriver.Input;

namespace SonicScrewdriver.Tests.Input;

public class MouseHotkeyTests
{
    [Fact]
    public void Side_and_middle_buttons_are_named_remappable_keys()
    {
        Assert.True(KeyNames.TryGetVirtualKey("Mouse4", out var x1)); Assert.Equal(0x05, x1);
        Assert.True(KeyNames.TryGetVirtualKey("Mouse5", out var x2)); Assert.Equal(0x06, x2);
        Assert.True(KeyNames.TryGetVirtualKey("MouseMiddle", out var mid)); Assert.Equal(0x04, mid);
        Assert.All(new[] { 4, 5, 6 }, vk => Assert.True(KeyNames.IsRemappable(vk) && MouseHotkeyHook.IsMouseButton(vk)));
        Assert.False(MouseHotkeyHook.IsMouseButton(0x01)); // never the left button
        Assert.False(MouseHotkeyHook.IsMouseButton(0x02)); // never the right button
    }

    [Fact]
    public void Chords_with_a_mouse_button_round_trip()
    {
        Assert.True(Hotkey.TryParse("Ctrl+Mouse4", out var chord));
        Assert.Equal(new Hotkey(Modifiers.Ctrl, 0x05), chord);
        Assert.Equal("Ctrl+Mouse4", chord.ToString());
        Assert.True(Hotkey.TryParse("Mouse5", out var bare, allowBare: true));
        Assert.Equal("Mouse5", bare.ToString());
        Assert.False(Hotkey.TryParse("Mouse5", out _)); // a bare chord needs allowBare
    }

    [Fact]
    public void A_mouse_message_maps_to_its_button_and_the_others_to_none()
    {
        Assert.Equal(0x04, MouseHotkeyHook.ButtonOf(0x207, 0));
        Assert.Equal(0x04, MouseHotkeyHook.ButtonOf(0x208, 0));
        Assert.Equal(0x05, MouseHotkeyHook.ButtonOf(0x20B, 1u << 16));
        Assert.Equal(0x06, MouseHotkeyHook.ButtonOf(0x20C, 2u << 16));
        Assert.Equal(0, MouseHotkeyHook.ButtonOf(0x20B, 3u << 16));
        Assert.Equal(0, MouseHotkeyHook.ButtonOf(0x201, 0)); // left button down
        Assert.Equal(0, MouseHotkeyHook.ButtonOf(0x204, 0)); // right button down
    }
}
