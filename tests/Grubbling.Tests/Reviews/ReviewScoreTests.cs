using Grubbling.DayPlans;
using Grubbling.Reviews;
using Xunit;

namespace Grubbling.Tests.Reviews;

public sealed class ReviewScoreTests
{
    [Fact]
    public void Line_ReadsTheGoalsRulesSavingAndProblems_InOrder()
    {
        var goals = new List<GoalReview>
        {
            Goal(met: true, saved: 5.00m),
            Goal(met: true, saved: 7.40m),
            Goal(met: true),
            Goal(met: true)
        };

        var rules = new List<RuleReview> { Rule(missed: false), Rule(missed: true) };
        var problems = new List<ReviewProblem> { new("Water heater unavailable", 3) };

        Assert.Equal(
            "4 of 4 goals met · 1 of 2 rules followed · 12.40 SEK saved · 1 problem",
            ReviewScore.Line(goals, rules, problems));
    }

    [Fact]
    public void Line_SaysOneOfOne_ForOneRuleThatFollowed()
    {
        var rules = new List<RuleReview> { Rule(missed: false) };

        Assert.Equal("1 of 1 rule followed · no problems", ReviewScore.Line([], rules, []));
    }

    [Fact]
    public void Line_SaysAllRulesFollowed_WhenNoneWasMissed()
    {
        var rules = new List<RuleReview> { Rule(missed: false), Rule(missed: false) };

        Assert.Equal("2 of 2 rules followed · no problems", ReviewScore.Line([], rules, []));
    }

    [Fact]
    public void Line_PluralisesTheRules_WhenSomeWereMissed()
    {
        var rules = new List<RuleReview> { Rule(missed: false), Rule(missed: false), Rule(missed: true) };

        Assert.Equal("2 of 3 rules followed · no problems", ReviewScore.Line([], rules, []));
    }

    [Fact]
    public void Line_CountsAnActionThatWasNotFollowed_AsAMissedRule()
    {
        var rule = new RuleReview
        {
            Actions = [new RuleActionReview("switch.turn_on", "switch.floor_heat", Followed: false)]
        };

        Assert.True(ReviewScore.WasMissed(rule));
        Assert.Equal("0 of 1 rule followed · no problems", ReviewScore.Line([], [rule], []));
    }

    [Fact]
    public void Line_LeavesOutARule_WhoseDeviceWasNotJudged()
    {
        var judged = new RuleReview
        {
            Actions = [new RuleActionReview("switch.turn_on", "switch.floor_heat", Followed: true)]
        };

        var unjudged = new RuleReview
        {
            Actions = [new RuleActionReview("notify.phone", null, Followed: null)]
        };

        Assert.Equal("1 of 1 rule followed · no problems", ReviewScore.Line([], [judged, unjudged], []));
    }

    [Fact]
    public void Line_SaysNotJudged_WhenNoRuleCouldBeJudged()
    {
        var unjudged = new RuleReview
        {
            Actions = [new RuleActionReview("switch.turn_on", "switch.floor_heat", Followed: null)]
        };

        Assert.Equal("1 rule not judged · no problems", ReviewScore.Line([], [unjudged], []));
    }

    [Fact]
    public void Line_NeverCountsAnUnjudgedRuleAsFollowed()
    {
        var unjudged = new RuleReview
        {
            Actions = [new RuleActionReview("switch.turn_on", "switch.floor_heat", Followed: null)]
        };

        Assert.DoesNotContain("followed", ReviewScore.Line([], [unjudged], []));
    }

    [Fact]
    public void Line_LeavesOutTheSaving_WhenNoGoalHasOne()
    {
        var goals = new List<GoalReview> { Goal(met: true), Goal(met: false) };

        Assert.Equal("1 of 2 goals met · no problems", ReviewScore.Line(goals, [], []));
    }

    [Fact]
    public void Line_PluralisesTheProblems()
    {
        var problems = new List<ReviewProblem> { new("A", 1), new("B", 2) };

        Assert.Equal("2 problems", ReviewScore.Line([], [], problems));
    }

    [Fact]
    public void SavedUnit_DropsPerKilowattHour_BecauseTheSavingIsInMoney()
    {
        var goals = new List<GoalReview> { Goal(met: true, saved: 1.00m, unit: "SEK/kWh") };

        Assert.Equal("SEK", ReviewScore.SavedUnit(goals));
    }

    [Fact]
    public void SavedTotal_IsNull_WhenNoGoalHasASaving()
    {
        Assert.Null(ReviewScore.SavedTotal([Goal(met: true), Goal(met: true)]));
    }

    [Fact]
    public void Line_SaysTheLowerings_AndTheColdestReading()
    {
        var lowerings = new List<AdjustmentReview> { Lowering("restored", coldest: 20.2m) };

        Assert.Equal("1 lowering, coldest 20.2 °C · no problems", ReviewScore.Line([], [], [], 0, lowerings));
    }

    [Fact]
    public void Line_CountsTheLoweringsThatEndedEarly()
    {
        var lowerings = new List<AdjustmentReview> { Lowering("restored"), Lowering("ended_early") };

        Assert.Equal("2 lowerings, 1 ended early · no problems", ReviewScore.Line([], [], [], 0, lowerings));
    }

    [Fact]
    public void Line_SaysNothingAboutLowerings_WhenThereWereNone()
    {
        Assert.Equal("no problems", ReviewScore.Line([], [], [], 0, []));
    }

    [Fact]
    public void Line_PutsTheLowerings_AfterTheLimits_AndBeforeTheSaving()
    {
        var goals = new List<GoalReview> { Goal(met: true, saved: 5.00m) };
        var lowerings = new List<AdjustmentReview> { Lowering("restored", coldest: 20.2m) };

        Assert.Equal(
            "1 of 1 goals met · 2 limits stepped in · 1 lowering, coldest 20.2 °C · 5.00 SEK saved · no problems",
            ReviewScore.Line(goals, [], [], 2, lowerings));
    }

    static AdjustmentReview Lowering(string how, decimal? coldest = null)
    {
        return new AdjustmentReview
        {
            InstructionId = "abc12345",
            EntityId = "climate.heat_pump",
            How = how,
            LowestGuard = coldest is null ? null : new LowestGuardReading("Living room", coldest.Value)
        };
    }

    static GoalReview Goal(bool met, decimal? saved = null, string? unit = "SEK/kWh")
    {
        return new GoalReview { InstructionId = "abc12345", EntityId = "switch.water_heater", Met = met, Saved = saved, Unit = unit };
    }

    // A rule with one device action, judged as followed unless it was missed.
    static RuleReview Rule(bool missed)
    {
        return new RuleReview
        {
            InstructionId = "abc12345",
            Missed = missed,
            Actions = [new RuleActionReview("switch.turn_on", "switch.floor_heat", Followed: !missed)]
        };
    }
}
