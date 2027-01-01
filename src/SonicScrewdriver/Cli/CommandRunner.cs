using SonicScrewdriver.Audio;
using SonicScrewdriver.Bindings;

namespace SonicScrewdriver.Cli;

/// <summary>Executes a parsed command against the running app. UI thread only.</summary>
public sealed class CommandRunner
{
    private readonly IAudioSessionService _audio;
    private readonly Func<bool> _competitive;
    private readonly Action<bool> _setCompetitive;

    public CommandRunner(IAudioSessionService audio, Func<bool> competitive, Action<bool> setCompetitive)
    {
        _audio = audio;
        _competitive = competitive;
        _setCompetitive = setCompetitive;
    }

    /// <summary>Applies the named profile; false when there is none.</summary>
    public Func<string, bool> ApplyProfile { get; set; } = _ => false;
    /// <summary>Mutes everything or restores it; false when there was nothing to mute.</summary>
    public Func<bool> ToggleMuteAll { get; set; } = () => false;
    /// <summary>Mutes every app but this one (whatever was muted before is restored first).</summary>
    public Action<string> MuteOthers { get; set; } = _ => { };
    /// <summary>Restores what "mute everything" or "mute the others" muted; nothing to do is not an error.</summary>
    public Action UnmuteAll { get; set; } = () => { };
    /// <summary>Toggles the default microphone; false when there is none.</summary>
    public Func<bool> ToggleMic { get; set; } = () => false;
    /// <summary>Mutes (true) or unmutes the default microphone; false when there is none.</summary>
    public Func<bool, bool> SetMic { get; set; } = _ => false;
    /// <summary>Switches an option by id; false when it cannot be done now (the settings window is open).</summary>
    public Func<string, bool> ToggleOption { get; set; } = _ => false;
    /// <summary>The exe of the window in front, for the app name "foreground".</summary>
    public Func<string?> ForegroundExe { get; set; } = () => null;
    /// <summary>Outputs included in the cycle; empty means every active one.</summary>
    public Func<IReadOnlyCollection<string>> CycleDeviceIds { get; set; } = () => Array.Empty<string>();

    public ExitCode Run(Command command)
    {
        if (command.Kind == CommandKind.ToggleCompetitive)
        {
            _setCompetitive(!_competitive());
            return ExitCode.Ok;
        }
        // Like the shortcuts, commands are off in competitive mode.
        if (_competitive()) return ExitCode.Refused;

        var exe = command.Target ?? "";
        if (exe == Target.NormalizeExe("foreground")) // resolved here: never a process lookup in competitive mode
        {
            if (ForegroundExe() is not { Length: > 0 } front) return ExitCode.NotFound;
            exe = front;
        }
        switch (command.Kind)
        {
            case CommandKind.Set:
                if (!_audio.SetVolume(exe, _audio.Limits.Clamp(exe, command.Percent / 100f))) return ExitCode.NotFound;
                if (command.Percent > 0 && _audio.GetMute(exe) == true) _audio.SetMute(exe, false);
                return ExitCode.Ok;
            case CommandKind.Mute: return _audio.SetMute(exe, true) ? ExitCode.Ok : ExitCode.NotFound;
            case CommandKind.Unmute: return _audio.SetMute(exe, false) ? ExitCode.Ok : ExitCode.NotFound;
            case CommandKind.ToggleMute: return _audio.ToggleMute(exe) is null ? ExitCode.NotFound : ExitCode.Ok;
            case CommandKind.Profile: return ApplyProfile(exe) ? ExitCode.Ok : ExitCode.NotFound;
            case CommandKind.MuteAll: return ToggleMuteAll() ? ExitCode.Ok : ExitCode.NotFound;
            case CommandKind.MuteOthers:
                if (_audio.GetVolume(exe) is null) return ExitCode.NotFound; // never mute everything for an app that is not there
                MuteOthers(exe);
                return ExitCode.Ok;
            case CommandKind.UnmuteAll: UnmuteAll(); return ExitCode.Ok;
            case CommandKind.Output: return Output(command.Target ?? "");
            case CommandKind.MicMute: return ToggleMic() ? ExitCode.Ok : ExitCode.NotFound;
            case CommandKind.VolumeUp: return Step(exe, command.Percent);
            case CommandKind.VolumeDown: return Step(exe, -command.Percent);
            case CommandKind.Master:
                if (!HasOutput()) return ExitCode.NotFound;
                _audio.MasterVolume = command.Percent / 100f;
                if (command.Percent > 0) _audio.MasterMuted = false;
                return ExitCode.Ok;
            case CommandKind.ToggleMasterMute:
                if (!HasOutput()) return ExitCode.NotFound;
                _audio.MasterMuted = !_audio.MasterMuted;
                return ExitCode.Ok;
            case CommandKind.NextOutput: return Cycle(1);
            case CommandKind.PreviousOutput: return Cycle(-1);
            case CommandKind.Toggle: return ToggleOption(exe) ? ExitCode.Ok : ExitCode.Busy;
            case CommandKind.MicOn: return SetMic(false) ? ExitCode.Ok : ExitCode.NotFound;
            case CommandKind.MicOff: return SetMic(true) ? ExitCode.Ok : ExitCode.NotFound;
            default: return ExitCode.Usage;
        }
    }

    private bool HasOutput() => _audio.GetDevices().Any(d => d.IsDefault);

    /// <summary>Like the shortcuts: the maximum volume applies and the app is unmuted.</summary>
    private ExitCode Step(string exe, int percent)
    {
        if (_audio.GetVolume(exe) is not { } current) return ExitCode.NotFound;
        var next = _audio.Limits.Clamp(exe, Math.Clamp(MathF.Round(current + percent / 100f, 4), 0f, 1f));
        if (!_audio.SetVolume(exe, next)) return ExitCode.NotFound;
        if (_audio.GetMute(exe) == true) _audio.SetMute(exe, false);
        return ExitCode.Ok;
    }

    /// <summary>The device with exactly this name, else the only one whose name contains it.</summary>
    private ExitCode Output(string name)
    {
        var devices = _audio.GetDevices();
        var matches = devices.Where(d => string.Equals(d.Name, name, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (matches.Count == 0) matches = devices.Where(d => d.Name.Contains(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (matches.Count != 1) return ExitCode.NotFound;
        return matches[0].IsDefault || _audio.SetDefaultDevice(matches[0].Id) ? ExitCode.Ok : ExitCode.NotFound;
    }

    private ExitCode Cycle(int direction)
    {
        var devices = _audio.GetDevices();
        var current = devices.FirstOrDefault(d => d.IsDefault)?.Id;
        var next = DeviceCycle.Next(DeviceCycle.Order(devices), current, CycleDeviceIds(), direction);
        if (next is null) return ExitCode.NotFound;
        return next == current || _audio.SetDefaultDevice(next) ? ExitCode.Ok : ExitCode.NotFound;
    }
}
