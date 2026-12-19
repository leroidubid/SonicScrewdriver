namespace SonicScrewdriver.Settings;

/// <summary>What the setup wizard asks for. Everything else stays as it is.</summary>
public sealed record WizardChoices(string Language, bool Shortcuts, bool MicrophoneInMixer, bool NotifyDeviceChanges, bool CheckUpdates);

/// <summary>The logic of the first-run wizard, without any window: when it appears and what its answers change.</summary>
public static class FirstRunWizard
{
    /// <summary>
    /// The wizard opens by itself only on a new install: no settings file yet, not in competitive mode, and not a
    /// command line call (--set, --mute...). A settings file that exists but is unreadable counts as existing.
    /// </summary>
    public static bool ShouldShow(bool settingsFileExisted, bool competitiveMode, bool commandLine) =>
        !settingsFileExisted && !competitiveMode && !commandLine;

    /// <summary>The answers that match the current settings: the starting point of the wizard.</summary>
    public static WizardChoices ChoicesFrom(AppSettings s) => new(
        AppSettings.SanitizeLanguage(s.Language),
        Shortcuts: s.Bindings.Count > 0,
        s.MicrophoneInMixer,
        s.NotifyDeviceChanges,
        s.CheckUpdatesAtStart);

    /// <summary>
    /// Writes the answers into <paramref name="s"/>. "Shortcuts on" keeps the user's own shortcuts and only adds the default
    /// one (Ctrl + media keys on the app in use) when there is none; "off" removes the Ctrl shortcuts. Nothing else is touched.
    /// </summary>
    public static void Apply(AppSettings s, WizardChoices c)
    {
        s.Language = AppSettings.SanitizeLanguage(c.Language);
        if (!c.Shortcuts) s.Bindings.Clear();
        else if (s.Bindings.Count == 0) s.Bindings.AddRange(AppSettings.CreateDefault().Bindings);
        s.MicrophoneInMixer = c.MicrophoneInMixer;
        s.NotifyDeviceChanges = c.NotifyDeviceChanges;
        s.CheckUpdatesAtStart = c.CheckUpdates;
    }
}
