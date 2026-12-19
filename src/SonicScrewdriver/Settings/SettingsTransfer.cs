using System.Text.Json;
using SonicScrewdriver.Localization;

namespace SonicScrewdriver.Settings;

/// <summary>Result of reading a settings file: the sanitized settings, or messages that say why the file is refused.</summary>
public sealed record SettingsImport(AppSettings? Settings, IReadOnlyList<string> Errors)
{
    public bool Ok => Settings is not null;
}

/// <summary>
/// Export and import of the settings as a JSON file (the same format as settings.json), to move them to another PC or keep a copy.
/// Pure: no file or window access.
/// </summary>
public static class SettingsTransfer
{
    private static readonly HashSet<string> KnownNames =
        typeof(AppSettings).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The settings as JSON. Left out: the skipped update version and the folded cards of this window (they belong to this installation).
    /// The settings given are not changed.
    /// </summary>
    public static string Export(AppSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, SettingsStore.Options);
        var copy = JsonSerializer.Deserialize<AppSettings>(json, SettingsStore.Options)!;
        copy.SkippedUpdateVersion = "";
        copy.CollapsedCards = null;
        return JsonSerializer.Serialize(copy, SettingsStore.Options);
    }

    /// <summary>
    /// Reads a settings file like the app does at start (missing parts get defaults, unknown parts are ignored, values are
    /// sanitized), then validates it. A file that is not a settings file, or does not validate, is refused with messages.
    /// </summary>
    public static SettingsImport Import(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Fail(Loc.T("The file is empty."));
        try
        {
            using (var doc = JsonDocument.Parse(json))
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.EnumerateObject().Any(p => KnownNames.Contains(p.Name)))
                    return Fail(Loc.T("This file does not look like a Sonic Screwdriver settings file."));
            }
            var s = JsonSerializer.Deserialize<AppSettings>(json, SettingsStore.Options);
            if (s is null) return Fail(Loc.T("This file does not look like a Sonic Screwdriver settings file."));
            s = SettingsStore.Normalize(s);
            var errors = s.Validate();
            return errors.Count > 0 ? new SettingsImport(null, errors) : new SettingsImport(s, Array.Empty<string>());
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or NullReferenceException or ArgumentException)
        {
            return Fail(Loc.T("This file is not valid settings JSON."));
        }
    }

    private static SettingsImport Fail(string message) => new(null, new[] { message });
}
