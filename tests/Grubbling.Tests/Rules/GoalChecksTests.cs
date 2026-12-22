using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class GoalChecksTests
{
    [Theory]
    [InlineData(0.2)]
    [InlineData(0.0)]
    [InlineData(12.5)]
    public void Check_ReportsRunHours_OutsideQuarterHourToTwelve(double runHours)
    {
        var goal = RuleFixtures.GoalFor("switch.water_heater");
        goal.RunHours = (decimal)runHours;

        var (problems, _) = CheckGoal(goal);

        Assert.Contains("runHours between 0.25 and 12", Assert.Single(problems));
    }

    [Theory]
    [InlineData(0.25)]
    [InlineData(2.0)]
    [InlineData(12.0)]
    public void Check_AcceptsRunHours_AtOrInsideTheLimits(double runHours)
    {
        var goal = RuleFixtures.GoalFor("switch.water_heater");
        goal.RunHours = (decimal)runHours;

        var (problems, _) = CheckGoal(goal);

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsGoal_WithoutReadyBy()
    {
        var goal = RuleFixtures.GoalFor("switch.water_heater");
        goal.ReadyBy = null;

        var (problems, _) = CheckGoal(goal);

        Assert.Contains("needs at least one readyBy time", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsGoal_WithEmptyReadyBy()
    {
        var goal = RuleFixtures.GoalFor("switch.water_heater");
        goal.ReadyBy = [];

        var (problems, _) = CheckGoal(goal);

        Assert.Contains("needs at least one readyBy time", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsReadyBy_WhichIsNotHHmm()
    {
        var goal = RuleFixtures.GoalFor("switch.water_heater");
        goal.ReadyBy = ["6:30"];

        var (problems, _) = CheckGoal(goal);

        Assert.Contains("Each readyBy time must be HH:mm", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsUnknownDay_InGoal()
    {
        var goal = RuleFixtures.GoalFor("switch.water_heater");
        goal.Days = ["sometimes"];

        var (problems, _) = CheckGoal(goal);

        Assert.Contains("'sometimes' is not a day", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsProtectedDevice_InGoal()
    {
        var goal = RuleFixtures.GoalFor("lock.garage");

        var (problems, _) = CheckGoal(goal);

        Assert.Contains("lock.garage is protected, so Grubbling will not plan it.", problems);
    }

    [Fact]
    public void Check_ReportsGoal_WithEntityNotInHome()
    {
        var goal = RuleFixtures.GoalFor("switch.nope");

        var (problems, _) = CheckGoal(goal);

        Assert.Contains("switch.nope is not a device in your home.", problems);
    }

    [Fact]
    public void Check_ReportsGoal_WithoutEntity()
    {
        var goal = RuleFixtures.GoalFor(null);

        var (problems, _) = CheckGoal(goal);

        Assert.Contains("The goal needs an entityId.", problems);
    }

    [Fact]
    public void Check_LeavesDeviceFactsToDeviceWarnings_SoNoWarningIsStoredHere()
    {
        var goal = RuleFixtures.GoalFor("switch.floor_heat");

        var (problems, warnings) = CheckGoal(goal);

        Assert.Empty(problems);
        Assert.Empty(warnings);
    }

    [Fact]
    public void DeviceWarnings_WarnsWhenDeviceIsNotShiftableAndHasNoPowerDraw()
    {
        var warnings = GoalChecks.DeviceWarnings(RuleFixtures.GoalFor("switch.floor_heat"), null);

        Assert.Equal(2, warnings.Count);
        Assert.Contains(warnings, warning => warning.Contains("not marked as shiftable"));
        Assert.Contains(warnings, warning => warning.Contains("no power draw"));
    }

    [Fact]
    public void DeviceWarnings_WarnsOnlyAboutPowerDraw_WhenDeviceIsShiftable()
    {
        var profile = new DeviceProfile { EntityId = "switch.boiler", CanShift = true };

        var warnings = GoalChecks.DeviceWarnings(RuleFixtures.GoalFor("switch.boiler"), profile);

        Assert.Contains("no power draw", Assert.Single(warnings));
    }

    [Fact]
    public void DeviceWarnings_IsEmpty_WhenDeviceIsShiftableWithPowerDraw()
    {
        var profile = new DeviceProfile { EntityId = "switch.water_heater", CanShift = true, PowerKw = 2m };

        var warnings = GoalChecks.DeviceWarnings(RuleFixtures.GoalFor("switch.water_heater"), profile);

        Assert.Empty(warnings);
    }

    [Fact]
    public void DeviceWarnings_IsEmpty_WhenTheGoalHasNoEntity()
    {
        var warnings = GoalChecks.DeviceWarnings(RuleFixtures.GoalFor(null), null);

        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData("cover.garage_door")]
    [InlineData("vacuum.kitchen")]
    public void Check_ReportsDomain_ThatCannotBePlanned(string entityId)
    {
        var (problems, _) = CheckGoal(RuleFixtures.GoalFor(entityId));

        Assert.Contains("cannot be planned", Assert.Single(problems));
    }

    [Theory]
    [InlineData("light.kitchen")]
    [InlineData("fan.hall")]
    [InlineData("climate.heat_pump")]
    [InlineData("water_heater.main")]
    public void Check_AcceptsPlannableDomain(string entityId)
    {
        var (problems, _) = CheckGoal(RuleFixtures.GoalFor(entityId));

        Assert.Empty(problems);
    }

    [Fact]
    public void Check_ReportsReadyByEntry_WhichIsNull_WithoutThrowing()
    {
        var goal = RuleFixtures.GoalFor("switch.water_heater");
        goal.ReadyBy = [null!];

        var (problems, _) = CheckGoal(goal);

        Assert.Contains("Each readyBy time must be HH:mm, such as 06:30.", problems);
    }

    static (List<string> Problems, List<string> Warnings) CheckGoal(Goal goal)
    {
        return RuleFixtures.Check(RuleFixtures.GoalInstruction(goal));
    }
}
