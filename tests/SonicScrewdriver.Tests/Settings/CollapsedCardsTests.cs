using System.IO;
using SonicScrewdriver.Settings;

namespace SonicScrewdriver.Tests.Settings;

public class CollapsedCardsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mixkeys-tests-" + Guid.NewGuid());
    private string File_ => Path.Combine(_dir, "settings.json");

    public CollapsedCardsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Default_is_everything_open() => Assert.Empty(new AppSettings().CollapsedCards);

    [Fact]
    public void Hand_edited_list_is_sanitized_and_roundtrips()
    {
        File.WriteAllText(File_, "{ \"CollapsedCards\": [\" Media keys \", \"media KEYS\", \"\", \"Updates\", null] }");
        var s = new SettingsStore(File_).Load();
        Assert.Equal(new[] { "Media keys", "Updates" }, s.CollapsedCards);
        new SettingsStore(File_).Save(s);
        Assert.Equal(s.CollapsedCards, new SettingsStore(File_).Load().CollapsedCards);
    }

    [Fact]
    public void Null_list_loads_as_empty()
    {
        File.WriteAllText(File_, "{ \"CollapsedCards\": null }");
        Assert.Empty(new SettingsStore(File_).Load().CollapsedCards);
    }
}
