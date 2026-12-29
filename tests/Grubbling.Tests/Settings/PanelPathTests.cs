using Grubbling.Settings;
using Xunit;

namespace Grubbling.Tests.Settings;

// The page a tap on a notification opens. It depends on where the add-on was installed from.
public sealed class PanelPathTests
{
    [Theory]
    [InlineData("local-grubbling", "/local_grubbling")]
    [InlineData("a1b2c3d4-grubbling", "/a1b2c3d4_grubbling")]
    public void InTheAddon_ThePathFollowsTheHostName(string hostName, string path)
    {
        var settings = new GrubblingSettings();

        AddonOptions.ApplySupervisorConnection(settings, "supervisor-token", hostName);

        Assert.Equal(path, settings.PanelPath);
    }

    [Fact]
    public void OutsideAnAddon_TheHostNameIsNotUsed()
    {
        var settings = new GrubblingSettings();

        AddonOptions.ApplySupervisorConnection(settings, supervisorToken: null, "my-computer");

        Assert.Equal("/local_grubbling", settings.PanelPath);
    }
}
