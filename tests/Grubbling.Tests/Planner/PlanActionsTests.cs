using Grubbling.Executor;
using Grubbling.Planner;
using Xunit;

namespace Grubbling.Tests.Planner;

public sealed class PlanActionsTests
{
    // 10:00 UTC. Tests say "10:00" and mean this moment.
    static readonly DateTimeOffset NowUtc = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Build_MakesATurnOnAtTheStartAndATurnOffAtTheEnd()
    {
        var blocks = new List<PlannedBlock> { Block(12, 14, "Water heater: cheapest 2 h before 06:30.") };

        var actions = Build(blocks);

        Assert.Equal(2, actions.Count);
        Assert.Equal("switch.turn_on", actions[0].Service);
        Assert.Equal(At(12), actions[0].AtUtc);
        Assert.Equal("Water heater: cheapest 2 h before 06:30.", actions[0].Reason);
        Assert.Equal("switch.turn_off", actions[1].Service);
        Assert.Equal(At(14), actions[1].AtUtc);
    }

    [Fact]
    public void Build_SetsTheInstructionAndTheEntityOnEveryAction()
    {
        var blocks = new List<PlannedBlock> { Block(12, 14, "Heat.") };

        var actions = Build(blocks);

        Assert.All(actions, action => Assert.Equal("inst0001", action.InstructionId));
        Assert.All(actions, action => Assert.Equal("switch.water_heater", action.EntityId));
    }

    [Fact]
    public void Build_UsesTheDomainInTheService()
    {
        var blocks = new List<PlannedBlock> { Block(12, 14, "Heat.") };

        var actions = PlanActions.Build("inst0001", "water_heater.main", "water_heater", blocks, false, NowUtc);

        Assert.Equal(["water_heater.turn_on", "water_heater.turn_off"], actions.Select(action => action.Service));
    }

    [Fact]
    public void Build_MergesTouchingBlocks_AndTheFirstReasonWins()
    {
        var blocks = new List<PlannedBlock>
        {
            Block(12, 13, "first"),
            Block(13, 14, "second")
        };

        var actions = Build(blocks);

        Assert.Equal(2, actions.Count);
        Assert.Equal(At(12), actions[0].AtUtc);
        Assert.Equal("first", actions[0].Reason);
        Assert.Equal(At(14), actions[1].AtUtc);
    }

    [Fact]
    public void Build_MergesOverlappingBlocks()
    {
        var blocks = new List<PlannedBlock>
        {
            Block(12, 14, "a"),
            Block(13, 15, "b")
        };

        var actions = Build(blocks);

        Assert.Equal([At(12), At(15)], actions.Select(action => action.AtUtc));
    }

    [Fact]
    public void Build_MergesBlocksGivenInAnyOrder()
    {
        var blocks = new List<PlannedBlock>
        {
            Block(13, 14, "b"),
            Block(12, 13, "a")
        };

        var actions = Build(blocks);

        Assert.Equal([At(12), At(14)], actions.Select(action => action.AtUtc));
        Assert.Equal("a", actions[0].Reason);
    }

    [Fact]
    public void Build_KeepsBlocksThatDoNotTouchApart()
    {
        var blocks = new List<PlannedBlock>
        {
            Block(15, 16, "later"),
            Block(12, 13, "earlier")
        };

        var actions = Build(blocks);

        Assert.Equal(
            [
                ("switch.turn_on", At(12)),
                ("switch.turn_off", At(13)),
                ("switch.turn_on", At(15)),
                ("switch.turn_off", At(16))
            ],
            actions.Select(action => (action.Service, action.AtUtc)));
    }

    [Fact]
    public void Build_DropsAnEmptyBlock()
    {
        var blocks = new List<PlannedBlock> { Block(12, 12, "empty") };

        var actions = Build(blocks);

        Assert.Empty(actions);
    }

    [Fact]
    public void Build_DropsActionsInThePast()
    {
        var blocks = new List<PlannedBlock>
        {
            Block(8, 9, "earlier today"),
            Block(11, 12, "later today")
        };

        var actions = Build(blocks);

        Assert.Equal([At(11), At(12)], actions.Select(action => action.AtUtc));
    }

    [Fact]
    public void Build_KeepsOnlyTheTurnOff_ForABlockThatIsRunningNow()
    {
        var blocks = new List<PlannedBlock> { Block(9, 11, "running") };

        var actions = Build(blocks, deviceIsOnNow: true);

        var action = Assert.Single(actions);
        Assert.Equal("switch.turn_off", action.Service);
        Assert.Equal(At(11), action.AtUtc);
    }

    [Fact]
    public void Build_TurnsOffAnUnplannedDevice_OneMinuteFromNow()
    {
        var blocks = new List<PlannedBlock> { Block(14, 15, "later") };

        var actions = Build(blocks, deviceIsOnNow: true);

        Assert.Equal(3, actions.Count);
        Assert.Equal("switch.turn_off", actions[0].Service);
        Assert.Equal(NowUtc.AddMinutes(1), actions[0].AtUtc);
        Assert.Equal("Not a planned running time, so Grubbling turns it off.", actions[0].Reason);
        Assert.Equal(At(14), actions[1].AtUtc);
        Assert.Equal(At(15), actions[2].AtUtc);
    }

    [Fact]
    public void Build_TurnsOffADeviceThatIsOnWithNoBlocks()
    {
        var actions = Build([], deviceIsOnNow: true);

        var action = Assert.Single(actions);
        Assert.Equal("switch.turn_off", action.Service);
        Assert.Equal(NowUtc.AddMinutes(1), action.AtUtc);
    }

    [Fact]
    public void Build_TurnsOffADeviceThatEndedABlockJustNow()
    {
        // The block ended at 10:00, the same moment as now. It is not running any more, so the device is unplanned.
        var blocks = new List<PlannedBlock> { Block(8, 10, "just ended") };

        var actions = Build(blocks, deviceIsOnNow: true);

        var action = Assert.Single(actions);
        Assert.Equal("switch.turn_off", action.Service);
        Assert.Equal(NowUtc.AddMinutes(1), action.AtUtc);
    }

    [Fact]
    public void Build_AddsNoSafetyTurnOff_WhenTheDeviceIsOff()
    {
        var actions = Build([], deviceIsOnNow: false);

        Assert.Empty(actions);
    }

    [Fact]
    public void Build_AddsNoSafetyTurnOff_WhenABlockCoversTheFirstMinute()
    {
        // The block starts right now, so its turn_on is in the past. Its turn_off still has to happen, and nothing else.
        var blocks = new List<PlannedBlock> { new(NowUtc, NowUtc.AddMinutes(30), "running") };

        var actions = Build(blocks, deviceIsOnNow: true);

        var action = Assert.Single(actions);
        Assert.Equal("switch.turn_off", action.Service);
        Assert.Equal(NowUtc.AddMinutes(30), action.AtUtc);
    }

    [Fact]
    public void Build_AddsNoSafetyTurnOff_WhenABlockStartsWithinTheFirstMinute()
    {
        var blocks = new List<PlannedBlock>
        {
            new(NowUtc.AddSeconds(30), NowUtc.AddHours(1), "starts soon")
        };

        var actions = Build(blocks, deviceIsOnNow: true);

        Assert.Equal(["switch.turn_on", "switch.turn_off"], actions.Select(action => action.Service));
        Assert.Equal(NowUtc.AddSeconds(30), actions[0].AtUtc);
    }

    [Fact]
    public void Build_AddsNoSafetyTurnOff_WhenABlockStartsExactlyOneMinuteFromNow()
    {
        // The turn_on at one minute takes over the device, so a turn_off at the same moment would clash with it.
        var blocks = new List<PlannedBlock>
        {
            new(NowUtc.AddMinutes(1), NowUtc.AddHours(1), "starts in a minute")
        };

        var actions = Build(blocks, deviceIsOnNow: true);

        Assert.Equal(["switch.turn_on", "switch.turn_off"], actions.Select(action => action.Service));
        Assert.Equal(NowUtc.AddMinutes(1), actions[0].AtUtc);
    }

    [Fact]
    public void Build_AddsSafetyTurnOff_WhenTheNextBlockStartsAfterTheFirstMinute()
    {
        var blocks = new List<PlannedBlock>
        {
            new(NowUtc.AddMinutes(2), NowUtc.AddHours(1), "later")
        };

        var actions = Build(blocks, deviceIsOnNow: true);

        Assert.Equal(
            [
                ("switch.turn_off", NowUtc.AddMinutes(1)),
                ("switch.turn_on", NowUtc.AddMinutes(2)),
                ("switch.turn_off", NowUtc.AddHours(1))
            ],
            actions.Select(action => (action.Service, action.AtUtc)));
    }

    static List<PlannedAction> Build(List<PlannedBlock> blocks, bool deviceIsOnNow = false)
    {
        return PlanActions.Build("inst0001", "switch.water_heater", "switch", blocks, deviceIsOnNow, NowUtc);
    }

    static DateTimeOffset At(int hour)
    {
        return new DateTimeOffset(2026, 11, 6, hour, 0, 0, TimeSpan.Zero);
    }

    static PlannedBlock Block(int startHour, int endHour, string reason)
    {
        return new PlannedBlock(At(startHour), At(endHour), reason);
    }
}
