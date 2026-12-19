using SonicScrewdriver.UI;

namespace SonicScrewdriver.Tests.UI;

public class SettingsSearchTests
{
    [Theory]
    [InlineData("Atténuation  AUTOMATIQUE", "attenuation automatique")]
    [InlineData("  Cœur  ", "coeur")]
    [InlineData("Ça va à l'été", "ca va a l'ete")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    public void Normalize_drops_case_accents_and_extra_spaces(string? text, string expected) =>
        Assert.Equal(expected, SettingsSearch.Normalize(text));

    [Fact]
    public void Empty_query_matches_everything() => Assert.True(SettingsSearch.Matches("  ", new[] { "x" }));

    [Fact]
    public void Query_matches_any_of_the_texts_ignoring_case_and_accents()
    {
        var texts = new[] { "Atténuation automatique", "Baisse les autres applications quand une voix parle." };
        Assert.True(SettingsSearch.Matches("ATTENUATION", texts));
        Assert.True(SettingsSearch.Matches("voix", texts));
        Assert.True(SettingsSearch.Matches("tenuation auto", texts));
        Assert.False(SettingsSearch.Matches("micro", texts));
    }

    [Fact]
    public void Every_word_must_be_found_but_not_in_the_same_text()
    {
        var texts = new[] { "Mute everything", "Shortcut" };
        Assert.True(SettingsSearch.Matches("shortcut mute", texts));
        Assert.False(SettingsSearch.Matches("mute volume", texts));
    }

    [Fact]
    public void Null_texts_are_ignored() => Assert.False(SettingsSearch.Matches("a", new string?[] { null }));
}
