using SonicScrewdriver.Audio;

namespace SonicScrewdriver.Tests.Audio;

public class NightLightTests
{
    private static byte[] Blob(byte state) => new byte[] { 0x43, 0x42, 0x01, 0x00, 0x0a, 0x02, 0x01, 0x00, 0x2a, 0x06, 0xab, 0xa7, 0x86, 0xd9, 0x06, 0x2a, 0x2b, 0x0e, state, 0x43, 0x42, 0x01, 0x00 };

    [Fact] public void Off_blob() => Assert.False(NightLight.Parse(Blob(0x13)));
    [Fact] public void On_blob() => Assert.True(NightLight.Parse(Blob(0x15)));
    [Fact] public void Unknown_state_byte() => Assert.Null(NightLight.Parse(Blob(0x00)));
    [Fact] public void Missing_short_or_foreign_blob() { Assert.Null(NightLight.Parse(null)); Assert.Null(NightLight.Parse(new byte[5])); Assert.Null(NightLight.Parse(new byte[40])); }
}
