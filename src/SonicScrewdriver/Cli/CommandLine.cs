using System.Globalization;
using SonicScrewdriver.Bindings;
using SonicScrewdriver.Localization;

namespace SonicScrewdriver.Cli;

public enum CommandKind
{
    Set, Mute, Unmute, ToggleMute, ToggleCompetitive, Profile, MuteAll, MicMute,
    VolumeUp, VolumeDown, Master, ToggleMasterMute, NextOutput, PreviousOutput, Toggle, MicOn, MicOff,
    MuteOthers, UnmuteAll, Output,
}

/// <summary>One parsed command: <see cref="Target"/> is an exe name (or a profile name, an output name, or an option id), <see cref="Percent"/> the level (Set, Master) or the step (volume up and down).</summary>
public sealed record Command(CommandKind Kind, string? Target = null, int Percent = 0)
{
    /// <summary>The arguments that rebuild this command (what a second launch hands to the running instance).</summary>
    public string[] ToArgs() => Kind switch
    {
        CommandKind.Set => new[] { "--set", Target!, Percent.ToString(CultureInfo.InvariantCulture) },
        CommandKind.Mute => new[] { "--mute", Target! },
        CommandKind.Unmute => new[] { "--unmute", Target! },
        CommandKind.ToggleMute => new[] { "--toggle-mute", Target! },
        CommandKind.Profile => new[] { "--profile", Target! },
        CommandKind.MuteAll => new[] { "--mute-all" },
        CommandKind.MuteOthers => new[] { "--mute-others", Target! },
        CommandKind.UnmuteAll => new[] { "--unmute-all" },
        CommandKind.Output => new[] { "--output", Target! },
        CommandKind.MicMute => new[] { "--mic-mute" },
        CommandKind.VolumeUp => new[] { "--volume-up", Target!, Percent.ToString(CultureInfo.InvariantCulture) },
        CommandKind.VolumeDown => new[] { "--volume-down", Target!, Percent.ToString(CultureInfo.InvariantCulture) },
        CommandKind.Master => new[] { "--master", Percent.ToString(CultureInfo.InvariantCulture) },
        CommandKind.ToggleMasterMute => new[] { "--toggle-master-mute" },
        CommandKind.NextOutput => new[] { "--next-output" },
        CommandKind.PreviousOutput => new[] { "--previous-output" },
        CommandKind.Toggle => new[] { "--toggle", Target! },
        CommandKind.MicOn => new[] { "--mic-on" },
        CommandKind.MicOff => new[] { "--mic-off" },
        CommandKind.ToggleCompetitive => new[] { "--toggle-competitive" },
        _ => throw new InvalidOperationException(Kind.ToString()),
    };
}

/// <summary>Process exit codes of a command line call (0 means done).</summary>
public enum ExitCode
{
    Ok = 0,
    Usage = 1,
    NotRunning = 2,
    NotFound = 3,
    Refused = 4,
    NoAnswer = 5,
    Busy = 6,
}

/// <summary>Parses <c>SonicScrewdriver.exe --set spotify.exe 30</c> and the other commands. Pure: no I/O.</summary>
public static class CommandLine
{
    public static string Usage => Loc.T(
        "Usage: SonicScrewdriver.exe --set <app> <0-100> | --volume-up <app> [step] | --volume-down <app> [step] | --mute <app> | --unmute <app> | --toggle-mute <app> | --master <0-100> | --toggle-master-mute | --next-output | --previous-output | --output <name> | --profile <name> | --mute-all | --mute-others <app> | --unmute-all | --mic-mute | --mic-on | --mic-off | --toggle <option> | --toggle-competitive | --help | --version");

    private const int DefaultStep = 5;

    /// <summary>What <c>--help</c> and <c>--version</c> print: answered by the second launch itself, the app does not need to run.</summary>
    public static string? LocalAnswer(IReadOnlyList<string> args, Version version) =>
        args.Count != 1 ? null : args[0].ToLowerInvariant() switch
        {
            "--help" => Usage,
            "--version" => "Sonic Screwdriver " + version,
            _ => null,
        };

    /// <summary>True when the arguments ask for a command (the first one starts with "--"); otherwise it is a plain launch.</summary>
    public static bool IsCommand(IReadOnlyList<string> args) => args.Count > 0 && args[0].StartsWith("--", StringComparison.Ordinal);

    /// <summary>Returns null and an error message when the arguments are not a valid command.</summary>
    public static Command? Parse(IReadOnlyList<string> args, out string error)
    {
        error = "";
        if (args.Count == 0) { error = Usage; return null; }
        var verb = args[0].ToLowerInvariant();
        var rest = args.Skip(1).ToList();
        switch (verb)
        {
            case "--set":
                if (rest.Count != 2) { error = Loc.T("--set needs an app and a percentage, e.g. --set spotify.exe 30."); return null; }
                var text = rest[1].Trim().TrimEnd('%');
                if (!TryPercent(text, out var percent))
                { error = Loc.F("\"{0}\" is not a percentage between 0 and 100.", rest[1]); return null; }
                return App(CommandKind.Set, rest[0], percent, out error);
            case "--mute": return AppOnly(CommandKind.Mute, verb, rest, out error);
            case "--unmute": return AppOnly(CommandKind.Unmute, verb, rest, out error);
            case "--toggle-mute": return AppOnly(CommandKind.ToggleMute, verb, rest, out error);
            case "--profile":
                // A profile name may contain spaces that the caller did not quote: join the rest.
                var name = string.Join(" ", rest).Trim();
                if (name.Length == 0) { error = Loc.T("--profile needs a profile name, e.g. --profile \"Game night\"."); return null; }
                return new Command(CommandKind.Profile, name);
            case "--volume-up": return Step(CommandKind.VolumeUp, verb, rest, out error);
            case "--volume-down": return Step(CommandKind.VolumeDown, verb, rest, out error);
            case "--master":
                if (rest.Count != 1) { error = Loc.T("--master needs a percentage, e.g. --master 40."); return null; }
                if (!TryPercent(rest[0].Trim().TrimEnd('%'), out var master))
                { error = Loc.F("\"{0}\" is not a percentage between 0 and 100.", rest[0]); return null; }
                return new Command(CommandKind.Master, null, master);
            case "--toggle-master-mute": return NoArgs(CommandKind.ToggleMasterMute, verb, rest, out error);
            case "--next-output": return NoArgs(CommandKind.NextOutput, verb, rest, out error);
            case "--previous-output": return NoArgs(CommandKind.PreviousOutput, verb, rest, out error);
            case "--mic-on": return NoArgs(CommandKind.MicOn, verb, rest, out error);
            case "--mic-off": return NoArgs(CommandKind.MicOff, verb, rest, out error);
            case "--toggle":
                if (rest.Count != 1 || Settings.OptionToggles.Find(rest[0]) is not { } option)
                { error = Loc.F("--toggle needs one option among: {0}.", string.Join(", ", Settings.OptionToggles.All.Select(t => t.Id))); return null; }
                return new Command(CommandKind.Toggle, option.Id);
            case "--mute-all": return NoArgs(CommandKind.MuteAll, verb, rest, out error);
            case "--mute-others": return AppOnly(CommandKind.MuteOthers, verb, rest, out error);
            case "--unmute-all": return NoArgs(CommandKind.UnmuteAll, verb, rest, out error);
            case "--output":
                // Like a profile name: device names contain spaces.
                var output = string.Join(" ", rest).Trim();
                if (output.Length == 0) { error = Loc.T("--output needs the name, or part of it, of an output device, e.g. --output headphones."); return null; }
                return new Command(CommandKind.Output, output);
            case "--mic-mute": return NoArgs(CommandKind.MicMute, verb, rest, out error);
            case "--toggle-competitive": return NoArgs(CommandKind.ToggleCompetitive, verb, rest, out error);
            default:
                error = Loc.F("Unknown command {0}.", args[0]) + " " + Usage;
                return null;
        }
    }

    private static bool TryPercent(string text, out int percent) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out percent) && percent <= 100;

    private static Command? Step(CommandKind kind, string verb, List<string> rest, out string error)
    {
        var step = DefaultStep;
        if (rest.Count is < 1 or > 2 || (rest.Count == 2 && (!TryPercent(rest[1].Trim().TrimEnd('%'), out step) || step is < 1 or > 50)))
        { error = Loc.F("{0} needs an app and an optional step from 1 to 50, e.g. {0} spotify.exe 5.", verb); return null; }
        return App(kind, rest[0], step, out error);
    }

    private static Command? App(CommandKind kind, string exe, int percent, out string error)
    {
        error = "";
        var normalized = Target.NormalizeExe(exe);
        if (normalized.Length == 0) { error = Loc.T("The app name is empty."); return null; }
        return new Command(kind, normalized, percent);
    }

    private static Command? AppOnly(CommandKind kind, string verb, List<string> rest, out string error)
    {
        if (rest.Count != 1) { error = Loc.F("{0} needs one app, e.g. {0} spotify.exe.", verb); return null; }
        return App(kind, rest[0], 0, out error);
    }

    private static Command? NoArgs(CommandKind kind, string verb, List<string> rest, out string error)
    {
        error = rest.Count == 0 ? "" : Loc.F("{0} takes no argument.", verb);
        return rest.Count == 0 ? new Command(kind) : null;
    }

    /// <summary>The message printed for a result (null when everything went well).</summary>
    public static string? Describe(ExitCode code, Command? command) => code switch
    {
        ExitCode.Ok => null,
        ExitCode.Usage => Usage,
        ExitCode.NotRunning => Loc.T("Sonic Screwdriver is not running. Start it first."),
        ExitCode.NotFound => command?.Kind switch
        {
            CommandKind.Profile => Loc.F("No profile named \"{0}\".", command.Target),
            CommandKind.MicMute or CommandKind.MicOn or CommandKind.MicOff => Loc.T("No microphone found."),
            CommandKind.Master or CommandKind.ToggleMasterMute or CommandKind.NextOutput or CommandKind.PreviousOutput => Loc.T("No output device"),
            CommandKind.MuteAll => Loc.T("Nothing is playing."),
            CommandKind.Output => Loc.F("No single output device matches \"{0}\".", command.Target),
            _ => Loc.F("{0} is not playing sound right now.", command?.Target),
        },
        ExitCode.Busy => Loc.T("The settings window is open: close it first."),
        ExitCode.Refused => Loc.T("Competitive mode is on: only --toggle-competitive is accepted. Turn it off first."),
        _ => Loc.T("Sonic Screwdriver did not answer."),
    };
}
