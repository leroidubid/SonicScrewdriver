using SonicScrewdriver.UI;

namespace SonicScrewdriver.Tests.UI;

public class WheelVolumeTests
{
    [Fact]
    public void Shift_makes_the_wheel_step_finer()
    {
        Assert.Equal(2, WheelVolume.Step(false));
        Assert.Equal(1, WheelVolume.Step(true));
    }
}
