using System.IO;
using SonicScrewdriver.Bindings;
using SonicScrewdriver.Input;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Settings;

public class FirstRunWizardTests
{
    [Theory]
    [InlineData(false, false, false, true)]  // new install
    [InlineData(true, false, false, false)]  // settings file already there
    [InlineData(false, true, false, false)]  // competitive mode
    [InlineData(false, false, true, false)]  // command line call
    public void The_wizard_shows_only_on_a_new_install_outside_competitive_and_command_line(bool existed, bool competitive, bool cli, bool expected) =>
        Assert.Equal(expected, FirstRunWizard.ShouldShow(existed, competitive, cli));

    [Fact]
    public void Choices_start_from_the_defaults()
    {
        var c = FirstRunWizard.ChoicesFrom(AppSettings.CreateDefault());
        Assert.Equal(new WizardChoices("auto", true, false, true, false), c);
    }

    [Fact]
    public void Applying_the_untouched_choices_changes_nothing()
    {
        var s = AppSettings.CreateDefault();
        FirstRunWizard.Apply(s, FirstRunWizard.ChoicesFrom(s));
        Assert.Equal(1, s.Bindings.Count);
        Assert.Equal("auto", s.Language);
        Assert.False(s.CheckUpdatesAtStart);
        Assert.True(s.NotifyDeviceChanges);
    }

    [Fact]
    public void Choices_are_written_to_the_settings()
    {
        var s = AppSettings.CreateDefault();
        FirstRunWizard.Apply(s, new WizardChoices("fr", false, true, false, true));
        Assert.Equal("fr", s.Language);
        Assert.Empty(s.Bindings);
        Assert.True(s.MicrophoneInMixer);
        Assert.False(s.NotifyDeviceChanges);
        Assert.True(s.CheckUpdatesAtStart);
    }

    [Fact]
    public void Shortcuts_on_adds_the_default_only_when_there_is_none_and_keeps_custom_ones()
    {
        var none = AppSettings.CreateDefault();
        none.Bindings.Clear();
        FirstRunWizard.Apply(none, FirstRunWizard.ChoicesFrom(none) with { Shortcuts = true });
        Assert.Equal(AppSettings.CreateDefault().Bindings, none.Bindings);

        var custom = new AppSettings { Bindings = { new KeyBinding(Modifiers.Alt, Target.Process("spotify.exe"), 3) } };
        FirstRunWizard.Apply(custom, FirstRunWizard.ChoicesFrom(custom));
        Assert.Equal(Modifiers.Alt, Assert.Single(custom.Bindings).Modifiers);
    }

    [Fact]
    public void An_unknown_language_becomes_auto()
    {
        var s = AppSettings.CreateDefault();
        FirstRunWizard.Apply(s, FirstRunWizard.ChoicesFrom(s) with { Language = "klingon" });
        Assert.Equal("auto", s.Language);
    }

    [Fact]
    public void The_result_survives_the_store_round_trip()
    {
        var path = Path.Combine(Path.GetTempPath(), "ss-firstrun-" + Guid.NewGuid().ToString("N"), "settings.json");
        try
        {
            var store = new SettingsStore(path);
            var s = store.Load();
            FirstRunWizard.Apply(s, new WizardChoices("en", false, true, true, false));
            store.Save(s);
            var back = store.Load();
            Assert.Empty(back.Bindings);
            Assert.True(back.MicrophoneInMixer);
            Assert.Equal("en", back.Language);
        }
        finally { try { Directory.Delete(Path.GetDirectoryName(path)!, true); } catch (IOException) { } }
    }
}
