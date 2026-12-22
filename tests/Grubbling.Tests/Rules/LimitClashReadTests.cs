using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

// A limit and a goal on one device are worked out when an instruction is read, and are never stored. A goal that must run in
// one go cannot be activated next to a limit.
public sealed class LimitClashReadTests
{
    const string Heater = "switch.floor_heat";

    [Fact]
    public async Task AOneRunGoalNextToALimit_ShowsTheProblem_WhenRead()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        await SaveLimitAsync(rig);
        await SaveGoalAsync(rig, runHours: 3m, oneRun: true);

        var read = await rig.Service.GetAsync("goal0001");

        Assert.Contains($"The limit would stop the program of {Heater} halfway.", read.Problems);
    }

    [Fact]
    public async Task TheClash_IsNotStored()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        await SaveLimitAsync(rig);
        await SaveGoalAsync(rig, runHours: 3m, oneRun: true);

        await rig.Service.GetAsync("goal0001");

        var stored = await rig.Store.GetAsync("goal0001");
        Assert.Empty(stored!.Problems);
        Assert.Empty(stored.Warnings);
    }

    [Fact]
    public async Task AOneRunGoalNextToALimit_CannotBeActivated()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        await SaveLimitAsync(rig);
        await SaveGoalAsync(rig, runHours: 3m, oneRun: true);

        var activated = await rig.Service.ActivateAsync("goal0001");

        Assert.Equal(InstructionStatus.Invalid, activated.Status);
        Assert.Contains($"The limit would stop the program of {Heater} halfway.", activated.Problems);
    }

    [Fact]
    public async Task AGoalLongerThanTheLimit_WarnsWhenRead_AndIsNotBlocked()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        await SaveLimitAsync(rig);
        await SaveGoalAsync(rig, runHours: 3m, oneRun: false);

        var read = await rig.Service.GetAsync("goal0001");

        Assert.Contains("The limit turns this device off after 120 min, so a run of 3 h will be split or cut short.", read.Warnings);
        Assert.DoesNotContain(read.Problems, LimitClashes.IsClashProblem);
    }

    [Fact]
    public async Task TheLimit_WarnsWhenRead_BecauseOfTheGoal()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, DraftReplies.FloorHeatRule);
        await SaveLimitAsync(rig);
        await SaveGoalAsync(rig, runHours: 3m, oneRun: false);

        var read = await rig.Service.GetAsync("limit001");

        Assert.Contains("The limit turns this device off after 120 min, so a run of 3 h will be split or cut short.", read.Warnings);
    }

    static Task SaveLimitAsync(InstructionRig rig)
    {
        return rig.Store.SaveAsync(new Instruction
        {
            Id = "limit001",
            Summary = "Floor heat at most 2 h",
            Status = InstructionStatus.Ready,
            Rule = new Rule
            {
                Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = Heater, To = "on", ForMinutes = 120 },
                Actions = [new RuleAction { Service = "switch.turn_off", EntityId = Heater }]
            }
        });
    }

    static Task SaveGoalAsync(InstructionRig rig, decimal runHours, bool oneRun)
    {
        return rig.Store.SaveAsync(new Instruction
        {
            Id = "goal0001",
            Summary = "Floor heat for the morning",
            Status = InstructionStatus.Ready,
            Goal = new Goal { EntityId = Heater, RunHours = runHours, OneRun = oneRun, ReadyBy = ["06:30"] }
        });
    }
}
