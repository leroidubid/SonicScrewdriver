using SonicScrewdriver.Localization;

namespace SonicScrewdriver.Settings;

/// <summary>
/// Saving the settings: the JSON file first, then the optional "run at logon" registry entry in its own step. A failure of
/// one step never undoes or skips the other; each failure comes back as a message for the user.
/// </summary>
public static class SaveSteps
{
    public static List<string> Run(Action saveFile, Action? changeStartup)
    {
        var problems = new List<string>();
        try { saveFile(); }
        catch (Exception ex) { problems.Add(Loc.F("Could not save settings: {0}. Changes apply until Sonic Screwdriver restarts.", ex.Message)); }
        if (changeStartup is null) return problems;
        try { changeStartup(); }
        catch (Exception ex) { problems.Add(Loc.F("Settings saved, but \"Start with Windows\" could not be changed: {0}", ex.Message)); }
        return problems;
    }
}
