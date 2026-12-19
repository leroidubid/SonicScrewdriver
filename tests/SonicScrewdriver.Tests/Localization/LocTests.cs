using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using SonicScrewdriver.Bindings;
using SonicScrewdriver.Input;
using SonicScrewdriver.Localization;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Localization;

public class LocTests
{
    [Theory]
    [InlineData("auto", "fr", "fr")]
    [InlineData("auto", "FR", "fr")]
    [InlineData("auto", "de", "en")]
    [InlineData(null, "fr", "fr")]
    [InlineData("", "en", "en")]
    [InlineData("fr", "en", "fr")]
    [InlineData("en", "fr", "en")]
    [InlineData(" FR ", "en", "fr")]
    [InlineData("klingon", "fr", "fr")]
    public void Language_resolves_from_the_setting_and_the_windows_language(string? setting, string windows, string expected) =>
        Assert.Equal(expected, Loc.Resolve(setting, windows));

    [Fact]
    public void English_is_the_default_and_the_fallback()
    {
        Assert.Equal("Remove", Loc.T("Remove"));
        using (Loc.Use("fr"))
        {
            Assert.Equal("Supprimer", Loc.T("Remove"));
            Assert.Equal("a text with no entry", Loc.T("a text with no entry"));
        }
        Assert.Equal("Remove", Loc.T("Remove"));
    }

    [Fact]
    public void Format_texts_fill_their_arguments_in_both_languages()
    {
        Assert.Equal("Row 3", Loc.F("Row {0}", 3));
        using (Loc.Use("fr")) Assert.Equal("Ligne 3", Loc.F("Row {0}", 3));
    }

    [Fact]
    public void Validate_messages_follow_the_language()
    {
        var settings = AppSettings.CreateDefault();
        settings.Bindings[0] = new KeyBinding(Modifiers.None, Target.Foreground, 5);
        Assert.Equal("Row 1: choose at least one modifier.", Assert.Single(settings.Validate()));
        using (Loc.Use("fr"))
            Assert.Equal("Ligne 1 : choisissez au moins un modificateur.", Assert.Single(settings.Validate()));
    }

    [Theory]
    [InlineData("fr", "fr")]
    [InlineData("EN", "en")]
    [InlineData("de", "auto")]
    [InlineData(null, "auto")]
    public void Saved_language_is_sanitized(string? text, string expected) => Assert.Equal(expected, AppSettings.SanitizeLanguage(text));

    // --- every text the app shows has a French entry, and the French table holds nothing else ---

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "SonicScrewdriver.sln"))) return dir.FullName;
        throw new InvalidOperationException("SonicScrewdriver.sln not found above " + AppContext.BaseDirectory);
    }

    private static IEnumerable<string> SourceFiles(string pattern) =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", "SonicScrewdriver"), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}Localization{Path.DirectorySeparatorChar}"));

    private static readonly Regex CodeKey = new(@"Loc\.[TF]\(\s*""((?:[^""\\]|\\.)*)""", RegexOptions.Compiled);
    private static readonly Regex XamlText = new(@"\b(?:Text|Content|Header|ToolTip|Title)=""([^""{][^""]*)""", RegexOptions.Compiled);
    private static readonly Regex XamlLocalize = new(@"\{loc:Localize '?([^'}]+)'?\}", RegexOptions.Compiled);

    /// <summary>The texts the code and the XAML hand to the localizer, without the ones that need no entry.</summary>
    private static HashSet<string> UsedKeys()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in SourceFiles("*.cs"))
            foreach (Match m in CodeKey.Matches(File.ReadAllText(file)))
                keys.Add(Regex.Unescape(m.Groups[1].Value));
        foreach (var file in SourceFiles("*.xaml"))
        {
            var xaml = File.ReadAllText(file);
            foreach (Match m in XamlText.Matches(xaml)) keys.Add(WebUtility.HtmlDecode(m.Groups[1].Value));
            foreach (Match m in XamlLocalize.Matches(xaml)) keys.Add(WebUtility.HtmlDecode(m.Groups[1].Value));
        }
        keys.RemoveWhere(Loc.IsExempt);
        return keys;
    }

    [Fact]
    public void Every_text_used_has_a_French_entry()
    {
        var missing = UsedKeys().Where(k => !French.Map.ContainsKey(k)).OrderBy(k => k).ToList();
        Assert.True(missing.Count == 0, "No French entry for:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void French_has_no_entry_that_nothing_uses()
    {
        var used = UsedKeys();
        var extra = French.Map.Keys.Where(k => !used.Contains(k)).OrderBy(k => k).ToList();
        Assert.True(extra.Count == 0, "French entries no text uses:\n" + string.Join("\n", extra));
    }

    [Fact]
    public void French_keeps_the_placeholders_of_the_English_text()
    {
        var placeholder = new Regex(@"\{\d+\}");
        foreach (var (english, french) in French.Map)
        {
            var a = placeholder.Matches(english).Select(m => m.Value).Distinct().OrderBy(v => v);
            var b = placeholder.Matches(french).Select(m => m.Value).Distinct().OrderBy(v => v);
            Assert.True(a.SequenceEqual(b), $"Placeholders differ: \"{english}\" / \"{french}\"");
            Assert.False(string.IsNullOrWhiteSpace(french), $"Empty French text for \"{english}\"");
        }
    }
}
