using Grubbling.HomeModel;
using Xunit;

namespace Grubbling.Tests.HomeModel;

// A device the agents may act on can never be protected, whether the user protected it or its domain did (covers, locks, alarms).
public sealed class AgentsMayActRuleTests
{
    const string Refused = "Agents cannot control a protected device. Untick the agents' right, or turn Protected off first.";

    [Fact]
    public void AgentsMayAct_WithProtected_IsRefused()
    {
        var profile = new DeviceProfile { EntityId = "switch.heater", AgentsMayAct = true, IsProtected = true };

        Assert.Equal(Refused, DeviceProfileRules.FindProblem(profile));
    }

    // Covers are protected by default, so the right is refused until the user says the cover is not protected.
    [Fact]
    public void AgentsMayAct_OnACoverThatIsProtectedByDefault_IsRefused()
    {
        var profile = new DeviceProfile { EntityId = "cover.garage", AgentsMayAct = true };

        Assert.Equal(Refused, DeviceProfileRules.FindProblem(profile));
    }

    [Fact]
    public void AgentsMayAct_OnACoverThatIsNotProtected_IsFine()
    {
        var profile = new DeviceProfile { EntityId = "cover.garage", AgentsMayAct = true, IsProtected = false };

        Assert.Null(DeviceProfileRules.FindProblem(profile));
    }

    [Fact]
    public void AgentsMayAct_OnAnUnprotectedSwitch_IsFine()
    {
        var profile = new DeviceProfile { EntityId = "switch.heater", AgentsMayAct = true };

        Assert.Null(DeviceProfileRules.FindProblem(profile));
    }

    // The right is only a problem together with protection, so a protected device without it is still fine.
    [Fact]
    public void WithoutAgentsMayAct_AProtectedDevice_IsFine()
    {
        var profile = new DeviceProfile { EntityId = "switch.heater", IsProtected = true };

        Assert.Null(DeviceProfileRules.FindProblem(profile));
    }
}
