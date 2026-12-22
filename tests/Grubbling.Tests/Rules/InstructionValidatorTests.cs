using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class InstructionValidatorTests
{
    [Fact]
    public void Check_HasNoProblemsOrWarnings_ForValidRule()
    {
        var instruction = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat"));

        var (problems, warnings) = RuleFixtures.Check(instruction);

        Assert.Empty(problems);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Check_HasNoProblemsOrWarnings_ForGoalOnShiftableDevice()
    {
        var instruction = RuleFixtures.GoalInstruction(RuleFixtures.GoalFor("switch.water_heater"));

        var (problems, warnings) = RuleFixtures.Check(instruction);

        Assert.Empty(problems);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Check_ReportsProblem_WhenInstructionHasNoRuleGoalOrAdjustment()
    {
        var (problems, _) = RuleFixtures.Check(new Instruction());

        Assert.Contains("no rule, goal or adjustment", Assert.Single(problems));
    }

    [Fact]
    public void Check_ReportsEachMissingEntityOnce_WhenSeveralActionsUseIt()
    {
        var rule = new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" },
            Actions =
            [
                new RuleAction { Service = "switch.turn_on", EntityId = "switch.nope" },
                new RuleAction { Service = "switch.turn_off", EntityId = "switch.nope" }
            ]
        };

        var (problems, _) = RuleFixtures.Check(RuleFixtures.RuleInstruction(rule));

        Assert.Equal("switch.nope is not a device in your home.", Assert.Single(problems));
    }

    [Fact]
    public void Check_DoesNotBlockADeviceThatIsNotShiftable()
    {
        // The device exists and nothing blocks it. Its shiftable and power facts are warnings from DeviceWarnings, read
        // when the instruction is read, so the draft can still be activated.
        var goal = RuleFixtures.GoalFor("switch.floor_heat");

        var (problems, warnings) = RuleFixtures.Check(RuleFixtures.GoalInstruction(goal));

        Assert.Empty(problems);
        Assert.Empty(warnings);
        Assert.Equal(2, GoalChecks.DeviceWarnings(goal, null).Count);
    }

    [Fact]
    public void FindConflicts_WarnsWhenReadyInstructionChangesSameDevice()
    {
        var candidate = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat"));
        var other = new Instruction
        {
            Id = "other001",
            Status = InstructionStatus.Ready,
            Summary = "Turn the floor heat off at night.",
            Rule = RuleFixtures.ActionRule("switch.turn_off", "switch.floor_heat")
        };

        var warnings = InstructionValidator.FindConflicts(candidate, [other]);

        var warning = Assert.Single(warnings);
        Assert.Contains("switch.floor_heat", warning);
        Assert.Contains("Turn the floor heat off at night.", warning);
    }

    // A rule that turns a heater off when it is warm and a limit that turns it off after a while agree. No warning.
    [Fact]
    public void FindConflicts_IgnoresTwoRulesThatOnlyTurnTheDeviceOff()
    {
        var candidate = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("climate.turn_off", "climate.sauna_ac"));
        var other = new Instruction
        {
            Id = "other001",
            Status = InstructionStatus.Active,
            Summary = "Turn the sauna AC off after 45 minutes.",
            Rule = RuleFixtures.ActionRule("climate.turn_off", "climate.sauna_ac")
        };

        var warnings = InstructionValidator.FindConflicts(candidate, [other]);

        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData(InstructionStatus.Ready)]
    [InlineData(InstructionStatus.Active)]
    public void FindConflicts_WarnsForReadyAndActive(string status)
    {
        var candidate = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat"));
        var other = new Instruction { Status = status, Rule = RuleFixtures.ActionRule("switch.turn_off", "switch.floor_heat") };

        var warnings = InstructionValidator.FindConflicts(candidate, [other]);

        Assert.Single(warnings);
    }

    [Theory]
    [InlineData(InstructionStatus.NeedsInfo)]
    [InlineData(InstructionStatus.Invalid)]
    [InlineData(InstructionStatus.Paused)]
    public void FindConflicts_IgnoresInstructionsThatAreNotReadyOrActive(string status)
    {
        var candidate = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat"));
        var other = new Instruction { Status = status, Rule = RuleFixtures.ActionRule("switch.turn_off", "switch.floor_heat") };

        var warnings = InstructionValidator.FindConflicts(candidate, [other]);

        Assert.Empty(warnings);
    }

    [Fact]
    public void FindConflicts_IgnoresTheCandidateItself()
    {
        var candidate = new Instruction
        {
            Id = "same0001",
            Status = InstructionStatus.Ready,
            Rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat")
        };

        var warnings = InstructionValidator.FindConflicts(candidate, [candidate]);

        Assert.Empty(warnings);
    }

    [Fact]
    public void FindConflicts_IgnoresOtherDevices()
    {
        var candidate = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat"));
        var other = new Instruction { Status = InstructionStatus.Ready, Rule = RuleFixtures.ActionRule("switch.turn_off", "switch.boiler") };

        var warnings = InstructionValidator.FindConflicts(candidate, [other]);

        Assert.Empty(warnings);
    }

    [Fact]
    public void FindConflicts_CountsGoalDeviceAsTarget()
    {
        var candidate = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_off", "switch.water_heater"));
        var other = new Instruction { Status = InstructionStatus.Active, Goal = RuleFixtures.GoalFor("switch.water_heater") };

        var warnings = InstructionValidator.FindConflicts(candidate, [other]);

        Assert.Single(warnings);
    }

    [Fact]
    public void FindConflicts_IgnoresNotifyActions_BecauseTheyHaveNoDevice()
    {
        var candidate = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("notify.notify", null));
        var other = new Instruction { Status = InstructionStatus.Ready, Rule = RuleFixtures.ActionRule("notify.mobile_app", null) };

        var warnings = InstructionValidator.FindConflicts(candidate, [other]);

        Assert.Empty(warnings);
    }

    [Fact]
    public void FindConflicts_DoesNotThrow_OnNullActionEntries()
    {
        var candidate = RuleFixtures.RuleInstruction(RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat"));
        var other = new Instruction { Status = InstructionStatus.Ready, Rule = new Rule { Actions = [null!] } };

        var warnings = InstructionValidator.FindConflicts(candidate, [other]);

        Assert.Empty(warnings);
    }
}
