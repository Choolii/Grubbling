using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class ActionChecksTests
{
    [Theory]
    [InlineData("switch.turn_on", "switch.floor_heat")]
    [InlineData("light.turn_off", "light.kitchen")]
    [InlineData("fan.turn_on", "fan.hall")]
    [InlineData("climate.set_temperature", "climate.heat_pump")]
    [InlineData("water_heater.set_operation_mode", "water_heater.main")]
    [InlineData("cover.open_cover", "cover.garage_door")]
    public void Check_AcceptsAllowedService_OnMatchingDevice(string service, string entityId)
    {
        var instruction = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule(service, entityId));

        var (problems, _) = RuleFixtures.Check(instruction);

        Assert.Empty(problems);
    }

    [Theory]
    [InlineData("switch.set_temperature", "switch.floor_heat")]
    [InlineData("switch.toggle", "switch.floor_heat")]
    [InlineData("light.toggle", "light.kitchen")]
    [InlineData("fan.toggle", "fan.hall")]
    [InlineData("vacuum.start", "vacuum.kitchen")]
    [InlineData("cover.toggle", "cover.garage_door")]
    [InlineData("climate.toggle", "climate.heat_pump")]
    public void Check_RefusesService_NotInAllowedList(string service, string entityId)
    {
        var instruction = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule(service, entityId));

        var (problems, _) = RuleFixtures.Check(instruction);

        Assert.Contains("is not an allowed service", Assert.Single(problems));
    }

    [Theory]
    [InlineData("turn_on")]
    [InlineData("switch.")]
    [InlineData(".turn_on")]
    [InlineData("switch.turn.on")]
    [InlineData("")]
    public void Check_ReportsServiceName_WhichIsNotDomainDotService(string service)
    {
        var instruction = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule(service, "switch.floor_heat"));

        var (problems, _) = RuleFixtures.Check(instruction);

        Assert.Contains("is not a service name", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsDomainMismatch_BetweenServiceAndEntity()
    {
        var instruction = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_on", "light.kitchen"));

        var (problems, _) = RuleFixtures.Check(instruction);

        Assert.Equal("switch.turn_on cannot run on light.kitchen. Use a light service for it.", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsDeviceAction_WithoutEntity()
    {
        var instruction = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_on", null));

        var (problems, _) = RuleFixtures.Check(instruction);

        Assert.Equal("The action switch.turn_on needs an entityId.", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsEntity_NotInHome()
    {
        var instruction = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_on", "switch.nope"));

        var (problems, _) = RuleFixtures.Check(instruction);

        Assert.Equal("switch.nope is not a device in your home.", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsProtectedDevice_ForAllowedService()
    {
        var instruction = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_off", "switch.safe_socket"));

        var (problems, _) = RuleFixtures.Check(instruction);

        Assert.Equal("switch.safe_socket is protected, so Grubbling will not change it.", Assert.Single(problems));
    }

    [Theory]
    [InlineData("notify.notify", null)]
    [InlineData("notify.mobile_app", "")]
    public void Check_AcceptsNotify_WithoutEntity_AndAnyServiceName(string service, string? entityId)
    {
        var instruction = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule(service, entityId));

        var (problems, _) = RuleFixtures.Check(instruction);

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsNotify_WhichNamesAnEntity()
    {
        var instruction = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("notify.notify", "switch.floor_heat"));

        var (problems, _) = RuleFixtures.Check(instruction);

        Assert.Equal("notify actions must not name an entity.", Assert.Single(problems));
    }

    [Theory]
    [InlineData("entity_id")]
    [InlineData("Entity_Id")]
    [InlineData("device_id")]
    [InlineData("area_id")]
    [InlineData("floor_id")]
    [InlineData("label_id")]
    public void Check_RefusesTargetKeys_InData(string key)
    {
        // Home Assistant merges data into the target, so this key would pick another device and skip the checks above.
        var action = new RuleAction
        {
            Service = "switch.turn_off",
            EntityId = "switch.floor_heat",
            Data = new() { [key] = System.Text.Json.JsonSerializer.SerializeToElement("switch.safe_socket") }
        };

        var (problems, _) = CheckAction(action);

        Assert.Contains("is not allowed in data", Assert.Single(problems));
    }

    [Fact]
    public void Check_AcceptsNotifyData_WithMessage()
    {
        var action = new RuleAction
        {
            Service = "notify.notify",
            Data = new() { ["message"] = System.Text.Json.JsonSerializer.SerializeToElement("The door is open") }
        };

        var (problems, _) = CheckAction(action);

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsEmptyActionEntry_WithoutThrowing()
    {
        var rule = new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" },
            Actions = [null!]
        };

        var (problems, _) = RuleFixtures.Check(RuleFixtures.RuleInstruction(rule));

        Assert.Equal("An empty action entry was found.", Assert.Single(problems));
    }

    static (List<string> Problems, List<string> Warnings) CheckAction(RuleAction action)
    {
        var rule = new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" },
            Actions = [action]
        };

        return RuleFixtures.Check(RuleFixtures.RuleInstruction(rule));
    }
}
