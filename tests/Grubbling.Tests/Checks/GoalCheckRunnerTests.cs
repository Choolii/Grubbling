using Grubbling.Agents;
using Grubbling.Checks;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PlannerRig;

namespace Grubbling.Tests.Checks;

// The goal checks, run at the end of the planner's pass. The history answers the same for every deadline, so these tests
// look at which deadlines get a check and when, not at the hours in each one.
public sealed class GoalCheckRunnerTests
{
    // At 05:36 UTC on 6 November, the deadlines of the last two days that passed more than five minutes ago are the two 06:30s.
    static readonly DateTimeOffset FifthDeadline = Utc(5, 5, 30);
    static readonly DateTimeOffset SixthDeadline = Utc(6, 5, 30);

    static readonly TimeZoneInfo StockholmZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public async Task EachDeadline_IsCheckedOnce_OnceItHasPassed()
    {
        await using var rig = new PlannerRig(Utc(6, 5, 36));
        var goal = await rig.SaveGoalAsync();
        rig.SetHistory(History(("on", Utc(5, 1)), ("off", Utc(5, 3))));

        await Pass(rig);
        await Pass(rig);

        var checks = await ChecksAsync(rig, goal);
        Assert.Equal([FifthDeadline, SixthDeadline], checks.Select(check => check.DeadlineUtc).Order());
        Assert.All(checks, check => Assert.True(check.DryRun));
        Assert.All(checks, check => Assert.Null(check.AveragePrice));
    }

    [Fact]
    public async Task ADeadline_IsNotChecked_UntilFiveMinutesAfterIt()
    {
        await using var rig = new PlannerRig(Utc(6, 5, 33));
        var goal = await rig.SaveGoalAsync();
        rig.SetHistory(History(("on", Utc(5, 1)), ("off", Utc(5, 3))));

        // The sixth deadline is three minutes old, so only the fifth is checked.
        await Pass(rig);
        Assert.Equal([FifthDeadline], (await ChecksAsync(rig, goal)).Select(check => check.DeadlineUtc));

        rig.Time.Now = Utc(6, 5, 36);
        await Pass(rig);
        Assert.Equal([FifthDeadline, SixthDeadline], (await ChecksAsync(rig, goal)).Select(check => check.DeadlineUtc).Order());
    }

    [Fact]
    public async Task ADeadlineBeforeTheGoalWasActivated_IsNotChecked()
    {
        await using var rig = new PlannerRig(Utc(6, 5, 36));

        // Switched on at 05:00 on the 5th, half an hour before the fifth deadline. A 2 h run no longer fit, so only the
        // sixth is checked.
        var goal = await rig.SaveGoalAsync(activatedUtc: Utc(5, 5));
        rig.SetHistory(History(("on", Utc(5, 1)), ("off", Utc(5, 3))));

        await Pass(rig);

        Assert.Equal([SixthDeadline], (await ChecksAsync(rig, goal)).Select(check => check.DeadlineUtc));
    }

    [Fact]
    public async Task TheFirstDeadline_IsChecked_WhenTheRunStillFitAfterActivation()
    {
        await using var rig = new PlannerRig(Utc(6, 5, 36));

        // Switched on at 01:00 on the 5th, four and a half hours before the fifth deadline. A 2 h run still fit.
        var goal = await rig.SaveGoalAsync(activatedUtc: Utc(5, 1));
        rig.SetHistory(History(("on", Utc(5, 1)), ("off", Utc(5, 3))));

        await Pass(rig);

        Assert.Equal([FifthDeadline, SixthDeadline], (await ChecksAsync(rig, goal)).Select(check => check.DeadlineUtc).Order());
    }

    [Fact]
    public async Task NoDeadlinesAreChecked_WhenTheGoalWasActivatedAfterThem()
    {
        await using var rig = new PlannerRig(Utc(6, 5, 36));
        var goal = await rig.SaveGoalAsync(activatedUtc: Utc(6, 9));
        rig.SetHistory(History(("on", Utc(5, 1)), ("off", Utc(5, 3))));

        await Pass(rig);

        Assert.Empty(await ChecksAsync(rig, goal));
    }

    [Fact]
    public async Task EmptyHistory_IsWarnedOnce_AcrossThreePasses()
    {
        // Only the sixth deadline is due, because the goal was activated after the fifth one's window began.
        await using var rig = new PlannerRig(Utc(6, 5, 36));
        var goal = await rig.SaveGoalAsync(activatedUtc: Utc(5, 5));
        rig.SetHistory("[]");

        await Pass(rig);
        await Pass(rig);
        await Pass(rig);

        Assert.Single(rig.App.Warnings.MessagesFrom(typeof(GoalCheckRunner).FullName!));
        Assert.Empty(await ChecksAsync(rig, goal));
    }

    [Fact]
    public void ActivationOf_IsTheActivationTime_WhenThereIsOne()
    {
        var instruction = new Instruction { Status = InstructionStatus.Active, ActivatedUtc = Utc(5, 5), UpdatedUtc = Utc(6, 1) };

        Assert.Equal(Utc(5, 5), GoalCheckRunner.ActivationOf(instruction));
    }

    // A goal switched on before ActivatedUtc was kept has no activation time, so its last save is used. Activating
    // sets UpdatedUtc, so this is the activation, or a later time, which skips deadlines but never invents a miss.
    [Fact]
    public void ActivationOf_IsTheLastSave_ForAnActiveGoalWithoutActivationTime()
    {
        var instruction = new Instruction { Status = InstructionStatus.Active, UpdatedUtc = Utc(6, 1) };

        Assert.Equal(Utc(6, 1), GoalCheckRunner.ActivationOf(instruction));
    }

    [Fact]
    public void ActivationOf_IsNull_ForAGoalThatIsNotActive()
    {
        var instruction = new Instruction { Status = InstructionStatus.Paused, UpdatedUtc = Utc(6, 1) };

        Assert.Null(GoalCheckRunner.ActivationOf(instruction));
    }

    [Fact]
    public async Task AFailedHistoryRead_GivesNoCheck_AndTheNextPassTriesAgain()
    {
        await using var rig = new PlannerRig(Utc(6, 5, 36));
        var goal = await rig.SaveGoalAsync();
        rig.SetHistoryFailure();

        await Pass(rig);
        Assert.Empty(await ChecksAsync(rig, goal));

        rig.SetHistory(History(("on", Utc(5, 1)), ("off", Utc(5, 3))));
        await Pass(rig);

        Assert.Equal(2, (await ChecksAsync(rig, goal)).Count);
    }

    // A goal that ran for two minutes of its two hours is missed. The agents that wait for it hear about it, at the check.
    [Fact]
    public async Task AGoalNotMet_IsPublished_ForTheAgents()
    {
        await using var rig = new PlannerRig(Utc(6, 5, 36));
        await rig.SaveGoalAsync();
        rig.SetHistory(History(("on", Utc(5, 1)), ("off", Utc(5, 3))));

        await rig.Get<GoalCheckRunner>().CheckDueAsync(StockholmZone, null, default);

        var published = Assert.Single(rig.Get<AgentEvents>().Take());
        Assert.Equal(GrubblingEventKinds.GoalMissed, published.Kind);
        Assert.Contains("deadline 06:30 missed", published.Text);
    }

    static Task Pass(PlannerRig rig)
    {
        return rig.Get<PlannerService>().PlanDueAsync();
    }

    static Task<List<GoalCheck>> ChecksAsync(PlannerRig rig, Instruction goal)
    {
        return rig.Get<GoalCheckStore>().ListAsync(goal.Id, GoalCheckStore.MaxEntries);
    }
}
