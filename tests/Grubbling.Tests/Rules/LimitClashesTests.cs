using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Rules;

// A limit and a goal on one device. The warnings and the problem are worked out for both directions, so the check is the
// same whichever of the two is read or activated.
public sealed class LimitClashesTests
{
    const string Plug = "switch.garage_plug";

    [Fact]
    public void AGoalLongerThanTheLimit_WarnsWhenTheGoalIsRead()
    {
        var goal = Goal(runHours: 3m);
        var warnings = LimitClashes.Warnings(goal, [Limit(120)]);

        Assert.Equal(["The limit turns this device off after 120 min, so a run of 3 h will be split or cut short."], warnings);
    }

    [Fact]
    public void ALimitAgainstALongerGoal_WarnsWhenTheLimitIsRead()
    {
        var limit = Limit(120);
        var warnings = LimitClashes.Warnings(limit, [Goal(runHours: 3m)]);

        Assert.Equal(["The limit turns this device off after 120 min, so a run of 3 h will be split or cut short."], warnings);
    }

    [Fact]
    public void AGoalThatFitsTheLimit_IsNotWarned()
    {
        Assert.Empty(LimitClashes.Warnings(Goal(runHours: 2m), [Limit(120)]));
    }

    [Fact]
    public void AGoalOfHalfAnHourLongerThanTheLimit_IsWarnedInMinutes()
    {
        // 2.5 hours is 150 minutes, which is longer than a 120 minute limit.
        Assert.Single(LimitClashes.Warnings(Goal(runHours: 2.5m), [Limit(120)]));
    }

    [Fact]
    public void ALimitThatIsNotLive_IsNotCompared()
    {
        var waiting = Limit(120, InstructionStatus.NeedsInfo);

        Assert.Empty(LimitClashes.Warnings(Goal(runHours: 3m), [waiting]));
    }

    [Fact]
    public void ALimitOnAnotherDevice_IsNotCompared()
    {
        var otherPlug = Limit(120, entityId: "switch.kitchen_plug");

        Assert.Empty(LimitClashes.Warnings(Goal(runHours: 3m), [otherPlug]));
    }

    [Fact]
    public void TwoLimits_AreNotCompared()
    {
        Assert.Empty(LimitClashes.Warnings(Limit(120), [Limit(60)]));
    }

    [Fact]
    public void AOneRunGoalLongerThanTheLimit_IsAProblemWhenTheGoalIsActivated()
    {
        var problems = LimitClashes.Problems(Goal(runHours: 3m, oneRun: true), [Limit(120)]);

        Assert.Equal([$"The limit would stop the program of {Plug} halfway."], problems);
    }

    [Fact]
    public void AOneRunGoal_IsNoWarning_OnlyAProblem()
    {
        Assert.Empty(LimitClashes.Warnings(Goal(runHours: 3m, oneRun: true), [Limit(120)]));
    }

    [Fact]
    public void ALimitAgainstAOneRunGoal_IsAProblemWhenTheLimitIsActivated()
    {
        var problems = LimitClashes.Problems(Limit(120), [Goal(runHours: 3m, oneRun: true)]);

        Assert.Equal([$"The limit would stop the program of {Plug} halfway."], problems);
    }

    [Fact]
    public void AOneRunGoalThatFitsTheLimit_HasNoProblem()
    {
        Assert.Empty(LimitClashes.Problems(Goal(runHours: 1m, oneRun: true), [Limit(120)]));
    }

    [Fact]
    public void AGoalThatIsNotOneRun_HasNoProblem()
    {
        Assert.Empty(LimitClashes.Problems(Goal(runHours: 3m), [Limit(120)]));
    }

    static Instruction Limit(int minutes, string status = InstructionStatus.Active, string entityId = Plug)
    {
        return new Instruction
        {
            Id = $"limit{minutes}{entityId.Length}",
            Status = status,
            Rule = new Rule
            {
                Trigger = new RuleTrigger { Type = RuleTypes.State, EntityId = entityId, To = "on", ForMinutes = minutes },
                Actions = [new RuleAction { Service = "switch.turn_off", EntityId = entityId }]
            }
        };
    }

    static Instruction Goal(decimal runHours, bool oneRun = false)
    {
        return new Instruction
        {
            Id = "goal0001",
            Status = InstructionStatus.Active,
            Goal = new Goal { EntityId = Plug, RunHours = runHours, OneRun = oneRun, ReadyBy = ["06:30"] }
        };
    }
}
