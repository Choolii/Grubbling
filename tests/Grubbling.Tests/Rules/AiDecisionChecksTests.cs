using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class AiDecisionChecksTests
{
    [Fact]
    public void AGoodDecision_HasNoProblems()
    {
        Assert.Empty(ProblemsOf(Decision()));
    }

    [Fact]
    public void AnUnknownTrigger_IsRefused()
    {
        Assert.Single(ProblemsOf(Decision(trigger: "sunset")));
    }

    [Fact]
    public void AProtectedDevice_IsRefused()
    {
        Assert.Single(ProblemsOf(Decision(entityId: "switch.safe_socket")));
    }

    [Fact]
    public void ADeviceTheHomeDoesNotHave_IsRefused()
    {
        Assert.Single(ProblemsOf(Decision(entityId: "switch.sauna")));
    }

    [Theory]
    [InlineData("switch.toggle")]
    [InlineData("switch.reload")]
    public void AServiceThatIsNotOnOrOff_IsRefused(string service)
    {
        Assert.Single(ProblemsOf(Decision(service: service)));
    }

    [Fact]
    public void AServiceOfAnotherKindOfDevice_IsRefused()
    {
        Assert.Contains("services of its own device", Assert.Single(ProblemsOf(Decision(service: "light.turn_on"))));
    }

    [Fact]
    public void NoServices_AndNoPurpose_AreBothRefused()
    {
        var decision = Decision(purpose: " ");
        decision.Services = [];

        Assert.Equal(2, ProblemsOf(decision).Count);
    }

    static AiDecision Decision(
        string trigger = "new_prices",
        string entityId = "switch.boiler",
        string service = "switch.turn_on",
        string purpose = "Decide if the boiler should be on.")
    {
        return new AiDecision { Trigger = trigger, EntityId = entityId, Services = [service], Purpose = purpose };
    }

    static List<string> ProblemsOf(AiDecision decision)
    {
        var home = TestHome.Create();
        var devices = home.Rooms.SelectMany(room => room.Devices).Concat(home.Unassigned).ToDictionary(device => device.EntityId);
        var findings = new Findings();

        AiDecisionChecks.Check(decision, devices, findings);

        return findings.Problems;
    }
}
