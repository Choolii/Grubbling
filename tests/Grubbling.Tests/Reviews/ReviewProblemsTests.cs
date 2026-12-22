using Grubbling.Reviews;
using Xunit;

namespace Grubbling.Tests.Reviews;

public sealed class ReviewProblemsTests
{
    [Fact]
    public void Merge_CountsTheSameTextOnce_WithItsCount()
    {
        var problems = ReviewProblems.Merge(["Water heater unavailable", "Price sensor relearned", "Water heater unavailable", "Water heater unavailable"]);

        Assert.Equal(["Water heater unavailable", "Price sensor relearned"], problems.Select(problem => problem.Text));
        Assert.Equal(3, problems[0].Count);
        Assert.Equal(1, problems[1].Count);
    }

    [Fact]
    public void Merge_KeepsAtMostTenLines()
    {
        var messages = Enumerable.Range(0, 15).Select(number => $"Problem {number:00}");

        var problems = ReviewProblems.Merge(messages);

        Assert.Equal(ReviewProblems.MaxLines, problems.Count);
    }

    [Fact]
    public void Merge_PutsTheMostFrequentFirst()
    {
        var problems = ReviewProblems.Merge(["Rare", "Often", "Often"]);

        Assert.Equal("Often", problems[0].Text);
    }

    [Fact]
    public void Top_AddsUpTheSameProblemOfSeveralDays()
    {
        var days = new[] { new ReviewProblem("Sensor", 2), new ReviewProblem("Sensor", 1), new ReviewProblem("Water", 2) };

        var top = ReviewProblems.Top(days, ReviewProblems.WeekLines);

        Assert.Equal([new ReviewProblem("Sensor", 3), new ReviewProblem("Water", 2)], top);
    }
}
