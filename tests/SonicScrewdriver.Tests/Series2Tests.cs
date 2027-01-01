using System.IO;
using SonicScrewdriver.Actions;
using SonicScrewdriver.Audio;
using SonicScrewdriver.Bindings;
using SonicScrewdriver.Cli;
using SonicScrewdriver.Input;
using SonicScrewdriver.Settings;
using SonicScrewdriver.Tests.Actions;
using SonicScrewdriver.UI;

namespace SonicScrewdriver.Tests;

public class Series2Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mixkeys-tests-" + Guid.NewGuid());
    private string PathFile => Path.Combine(_dir, "settings.json");
    public Series2Tests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    // The service lists the default device first: the list changes after each switch.
    private static void MakeDefault(FakeAudio audio, string id) =>
        audio.DeviceList = new[] { "a", "b", "c" }.OrderByDescending(x => x == id).ThenBy(x => x)
            .Select(x => new AudioDevice(x, "Device " + x.ToUpperInvariant(), x == id, 0.5f, false, Array.Empty<AudioApp>())).ToList();

    [Fact]
    public void The_output_cycle_reaches_every_device()
    {
        var audio = new FakeAudio();
        var runner = new CommandRunner(audio, () => false, _ => { });
        var current = "a";
        var seen = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            MakeDefault(audio, current);
            Assert.Equal(ExitCode.Ok, runner.Run(new Command(CommandKind.NextOutput)));
            seen.Add(current = audio.DefaultCalls[^1]);
        }
        Assert.Equal(new[] { "b", "c", "a" }, seen);
    }

    [Fact]
    public void An_output_is_chosen_by_name_only_when_one_matches()
    {
        var audio = new FakeAudio();
        MakeDefault(audio, "a");
        var runner = new CommandRunner(audio, () => false, _ => { });
        var command = CommandLine.Parse(new[] { "--output", "device", "c" }, out _)!;
        Assert.Equal(ExitCode.Ok, runner.Run(command));
        Assert.Equal("c", audio.DefaultCalls[^1]);
        Assert.Equal(ExitCode.NotFound, runner.Run(new Command(CommandKind.Output, "device")));
        Assert.Equal(command, CommandLine.Parse(command.ToArgs(), out _));
    }

    [Fact]
    public void Mute_others_needs_the_app_to_be_there()
    {
        var audio = new FakeAudio();
        audio.Apps["a.exe"] = (0.5f, false);
        var kept = new List<string>();
        var restored = 0;
        var runner = new CommandRunner(audio, () => false, _ => { }) { MuteOthers = kept.Add, UnmuteAll = () => restored++ };
        Assert.Equal(ExitCode.NotFound, runner.Run(CommandLine.Parse(new[] { "--mute-others", "gone" }, out _)!));
        Assert.Equal(ExitCode.Ok, runner.Run(CommandLine.Parse(new[] { "--mute-others", "a" }, out _)!));
        Assert.Equal(ExitCode.Ok, runner.Run(CommandLine.Parse(new[] { "--unmute-all" }, out _)!));
        Assert.Equal(new[] { "a.exe" }, kept);
        Assert.Equal(1, restored);
    }

    [Fact]
    public void A_mouse_button_is_refused_for_the_competitive_shortcut()
    {
        Assert.NotEmpty(new AppSettings { CompetitiveHotkey = "Ctrl+MouseMiddle" }.Validate());
        File.WriteAllText(PathFile, "{ \"CompetitiveHotkey\": \"Ctrl+MouseMiddle\" }");
        Assert.Null(new SettingsStore(PathFile).Load().CompetitiveHotkey);
    }

    [Fact]
    public void Option_shortcuts_are_checked_with_the_relay_off() =>
        Assert.NotEmpty(new AppSettings
        {
            MuteAllHotkey = "Ctrl+Alt+M",
            ToggleHotkeys = new() { ["osd"] = "Ctrl+Alt+M" },
        }.Validate());

    [Fact]
    public void A_locked_settings_file_uses_the_last_good_copy_and_is_not_lost()
    {
        var store = new SettingsStore(PathFile);
        store.Save(new AppSettings { OsdSeconds = 3 });
        store.Save(new AppSettings { OsdSeconds = 5 }); // the first version becomes the last good copy
        AppSettings loaded;
        using (new FileStream(PathFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) loaded = store.Load();
        Assert.True(store.Unreadable);
        Assert.Equal(3, loaded.OsdSeconds);
        store.Save(loaded);
        Assert.Contains("\"OsdSeconds\": 5", File.ReadAllText(PathFile + ".bak"));
    }

    [Fact]
    public void Small_wheel_deltas_add_up()
    {
        double remainder = 0, total = 0;
        for (var i = 0; i < 10; i++) total += WheelVolume.Accumulate(ref remainder, 12, 2);
        Assert.Equal(2, total);
        Assert.Equal(-2, WheelVolume.Accumulate(ref remainder, -120, 2));
    }

    [Fact]
    public void A_profile_master_level_unmutes_the_output()
    {
        var audio = new FakeAudio { MasterMuted = true };
        ProfileApplier.Apply(new VolumeProfile("p", new(), 40), audio);
        Assert.False(audio.MasterMuted);
    }

    [Fact]
    public void Moving_the_slider_of_a_muted_output_unmutes_it()
    {
        var audio = new FakeAudio { MasterMuted = true };
        var row = new DeviceViewModel(audio, audio.GetDevices()[0]);
        row.Volume = 30;
        Assert.False(row.Muted);
        Assert.False(audio.MasterMuted);
        Assert.Equal("Volume of Speakers", row.VolumeLabel);
    }
}
