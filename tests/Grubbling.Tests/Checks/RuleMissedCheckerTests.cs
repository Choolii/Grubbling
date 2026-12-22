using Grubbling.Agents;
using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Checks;

public sealed class RuleMissedCheckerTests
{
    static readonly DateTime Friday = new(2026, 11, 6);

    // The span of the tick in which 06:30 plus five minutes falls.
    static readonly DateTime From = Friday.AddHours(6).AddMinutes(30);
    static readonly DateTime To = Friday.AddHours(6).AddMinutes(36);

    [Fact]
    public async Task Missed_IsRecorded_WhenATimeRuleDidNotRunByItsDeadline()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync(TimeRule());
        rig.Socket.MarkUp(AutomationRig.StartUtc.AddHours(-1));

        await rig.Missed.CheckAsync(From, To, default);

        var missed = Assert.Single(await rig.Runs.ListAsync(instruction.Id, 10));
        Assert.True(missed.Missed);
        Assert.Null(missed.ContextId);
        Assert.Equal(AutomationRig.StartUtc, missed.FiredUtc);
        Assert.Equal(LogKinds.Warning, Assert.Single(await rig.Log.ListAsync(10)).Kind);
    }

    // The agents that wait for a missed rule hear about it, with the rule's name and the time it should have run.
    [Fact]
    public async Task Missed_IsPublished_ForTheAgents()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        await rig.SaveActiveRuleAsync(TimeRule());
        rig.Socket.MarkUp(AutomationRig.StartUtc.AddHours(-1));

        await rig.Missed.CheckAsync(From, To, default);

        var published = Assert.Single(rig.Events.Take());
        Assert.Equal(GrubblingEventKinds.RuleMissed, published.Kind);
        Assert.Equal("Floor heat on at 06:30 did not run at 06:30", published.Text);
    }

    [Fact]
    public async Task Missed_IsNotRecorded_WhenARunCameInTheWindow()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync(TimeRule());
        rig.Socket.MarkUp(AutomationRig.StartUtc.AddHours(-1));
        await rig.Runs.AddAsync(new RuleRun { InstructionId = instruction.Id, FiredUtc = AutomationRig.StartUtc.AddMinutes(1), ContextId = "ctx1" });

        await rig.Missed.CheckAsync(From, To, default);

        var run = Assert.Single(await rig.Runs.ListAsync(instruction.Id, 10));
        Assert.False(run.Missed);
    }

    [Fact]
    public async Task Missed_IsNotRecorded_ForARuleWithConditions()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var rule = TimeRule();
        rule.Conditions = [new RuleCondition { Type = RuleTypes.State, EntityId = "switch.floor_heat", Is = "on" }];
        var instruction = await rig.SaveActiveRuleAsync(rule);
        rig.Socket.MarkUp(AutomationRig.StartUtc.AddHours(-1));

        await rig.Missed.CheckAsync(From, To, default);

        Assert.Empty(await rig.Runs.ListAsync(instruction.Id, 10));
    }

    [Fact]
    public async Task Missed_IsNotRecorded_BeforeTheRuleWasSwitchedOn()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = new Instruction
        {
            Text = "Floor heat on at 06:30",
            Status = InstructionStatus.Active,
            Rule = TimeRule(),
            ActivatedUtc = AutomationRig.StartUtc.AddHours(1)
        };
        await rig.Store.SaveAsync(instruction);
        rig.Socket.MarkUp(AutomationRig.StartUtc.AddHours(-2));

        await rig.Missed.CheckAsync(From, To, default);

        Assert.Empty(await rig.Runs.ListAsync(instruction.Id, 10));
    }

    [Fact]
    public async Task Missed_IsNotRecorded_OnADayTheRuleDoesNotRun()
    {
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var rule = TimeRule();
        rule.Trigger!.Days = ["sat"];
        var instruction = await rig.SaveActiveRuleAsync(rule);
        rig.Socket.MarkUp(AutomationRig.StartUtc.AddHours(-1));

        await rig.Missed.CheckAsync(From, To, default);

        Assert.Empty(await rig.Runs.ListAsync(instruction.Id, 10));
    }

    [Fact]
    public async Task Missed_IsNotRecorded_WhenTheSocketIsDown()
    {
        // Events are not arriving, so a run cannot be seen. Nothing is written down as missed.
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync(TimeRule());

        await rig.Missed.CheckAsync(From, To, default);

        Assert.Empty(await rig.Runs.ListAsync(instruction.Id, 10));
    }

    [Fact]
    public async Task Missed_IsNotRecorded_WhenTheSocketCameUpAfterTheTriggerTime()
    {
        // The socket was down at 06:30, so a run then was never seen. It must not be written down as missed.
        using var folder = new TempDirectory();
        var rig = new AutomationRig(folder);
        var instruction = await rig.SaveActiveRuleAsync(TimeRule());
        rig.Socket.MarkUp(AutomationRig.StartUtc.AddMinutes(2));

        await rig.Missed.CheckAsync(From, To, default);

        Assert.Empty(await rig.Runs.ListAsync(instruction.Id, 10));
    }

    static Rule TimeRule()
    {
        return new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" },
            Actions = [new RuleAction { Service = "switch.turn_on", EntityId = "switch.floor_heat" }]
        };
    }
}
