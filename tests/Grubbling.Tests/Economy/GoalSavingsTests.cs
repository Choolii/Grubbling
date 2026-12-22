using Grubbling.Checks;
using Grubbling.Economy;
using Xunit;

namespace Grubbling.Tests.Economy;

public sealed class GoalSavingsTests
{
    static readonly Dictionary<string, string> Names = new() { ["heat1234"] = "Hot water for showers" };

    [Fact]
    public void DryRunChecks_AreLeftOut()
    {
        var checks = new List<GoalCheck> { Check("heat1234", 2m), Check("heat1234", 5m, dryRun: true) };

        var view = GoalSavings.Of(checks, Names);

        Assert.Equal(2m, view.Saved);
        Assert.Equal(1, view.Checks);
    }

    [Fact]
    public void Saved_IsNull_WhenNoCheckHasAFigure()
    {
        var checks = new List<GoalCheck> { Check("heat1234", null), Check("heat1234", null) };

        var view = GoalSavings.Of(checks, Names);

        Assert.Null(view.Saved);
        Assert.Equal(2, view.WithoutFigure);
        Assert.Null(Assert.Single(view.PerGoal).Saved);
    }

    [Fact]
    public void ChecksWithoutAFigure_AreCounted()
    {
        var checks = new List<GoalCheck> { Check("heat1234", 1.5m), Check("heat1234", null) };

        var view = GoalSavings.Of(checks, Names);

        Assert.Equal(1.5m, view.Saved);
        Assert.Equal(2, view.Checks);
        Assert.Equal(1, view.WithoutFigure);
        Assert.Equal(1, Assert.Single(view.PerGoal).WithoutFigure);
    }

    [Fact]
    public void PerGoal_UsesTheName_AndTheIdWhenThereIsNoName()
    {
        var checks = new List<GoalCheck> { Check("heat1234", 1m), Check("unnamed9", 1m) };

        var view = GoalSavings.Of(checks, Names);

        Assert.Equal("Hot water for showers", view.PerGoal.Single(goal => goal.InstructionId == "heat1234").Name);
        Assert.Equal("unnamed9", view.PerGoal.Single(goal => goal.InstructionId == "unnamed9").Name);
    }

    static GoalCheck Check(string instructionId, decimal? saved, bool dryRun = false)
    {
        return new GoalCheck { InstructionId = instructionId, Saved = saved, DryRun = dryRun };
    }
}
