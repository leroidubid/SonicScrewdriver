using SonicScrewdriver.Bindings;
using SonicScrewdriver.Input;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Settings;

public class SettingsTransferTests
{
    private static AppSettings Sample() => new()
    {
        Bindings = { new KeyBinding(Modifiers.Ctrl, Target.Foreground, 7) },
        StartWithWindows = true,
        MaxVolumes = { new AppLimit("game.exe", 60) },
        HiddenApps = { "hidden.exe" },
        DevicePriority = { new DeviceRef("{dev-1}", "Speakers") },
        SkippedUpdateVersion = "9.9.9",
        CollapsedCards = new List<string> { "Backup" },
        Language = "fr",
    };

    [Fact]
    public void Export_then_Import_roundtrips()
    {
        var result = SettingsTransfer.Import(SettingsTransfer.Export(Sample()));
        Assert.True(result.Ok);
        var s = result.Settings!;
        Assert.Equal(7, Assert.Single(s.Bindings).StepPercent);
        Assert.True(s.StartWithWindows);
        Assert.Equal(60, Assert.Single(s.MaxVolumes).Percent);
        Assert.Equal("hidden.exe", Assert.Single(s.HiddenApps));
        Assert.Equal("{dev-1}", Assert.Single(s.DevicePriority).Id);
        Assert.Equal("fr", s.Language);
    }

    [Fact]
    public void Export_leaves_out_installation_state_and_keeps_the_input_unchanged()
    {
        var source = Sample();
        var s = SettingsTransfer.Import(SettingsTransfer.Export(source)).Settings!;
        Assert.Equal("", s.SkippedUpdateVersion);
        Assert.Null(s.CollapsedCards);
        Assert.Equal("9.9.9", source.SkippedUpdateVersion);
        Assert.NotNull(source.CollapsedCards);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json at all")]
    [InlineData("42")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"unrelated\": 1}")]
    [InlineData("{\"Bindings\": 5}")]
    [InlineData("{\"Bindings\": [")]
    public void Garbage_is_refused_with_a_message(string json)
    {
        var result = SettingsTransfer.Import(json);
        Assert.False(result.Ok);
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Unknown_fields_are_ignored()
    {
        var result = SettingsTransfer.Import("{\"StartWithWindows\": true, \"FromTheFuture\": {\"a\": 1}}");
        Assert.True(result.Ok);
        Assert.True(result.Settings!.StartWithWindows);
    }

    [Fact]
    public void An_old_file_missing_new_fields_gets_defaults()
    {
        var result = SettingsTransfer.Import("{\"StartWithWindows\": true}");
        var s = result.Settings!;
        Assert.Empty(s.Bindings); // same as a normal load: a file without the list has none
        Assert.Equal("auto", s.Language);
        Assert.True(s.MicGateHold);
        Assert.False(s.MicRelayEnabled);
        Assert.Empty(s.RoutingRules);
    }

    [Fact]
    public void Values_are_sanitized_like_a_normal_load()
    {
        var result = SettingsTransfer.Import(
            "{\"Bindings\":[{\"Modifiers\":\"Ctrl\",\"Target\":{\"Kind\":\"Foreground\"},\"StepPercent\":500}," +
            "{\"Modifiers\":\"Ctrl\",\"Target\":{\"Kind\":\"Foreground\"},\"StepPercent\":3}],\"Language\":\"klingon\"}");
        var s = result.Settings!;
        var b = Assert.Single(s.Bindings); // duplicate modifier set dropped
        Assert.Equal(50, b.StepPercent);
        Assert.Equal("auto", s.Language);
    }

    [Fact]
    public void A_file_that_does_not_validate_is_refused_with_its_errors()
    {
        var result = SettingsTransfer.Import("{\"MicRelayEnabled\": true, \"MicGateTargetExe\": \"steam.exe\"}");
        Assert.False(result.Ok);
        Assert.NotEmpty(result.Errors);
    }
}
