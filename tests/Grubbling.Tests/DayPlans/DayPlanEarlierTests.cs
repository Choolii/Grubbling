using Grubbling.DayPlans;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// A new plan reads the steps of the plan before it that have not ended, so a pre-heat under way is not started over.
public sealed class DayPlanEarlierTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // 00:02 on 4 December in Stockholm.
    static readonly DateTimeOffset Now = new(2026, 12, 3, 23, 2, 0, TimeSpan.Zero);

    [Fact]
    public void TheStepsNotEnded_AreKept_InLocalTime_AndInOrder()
    {
        var earlier = Plan(
            Step(Utc(3, 23, 20), Utc(4, 5, 0), 8m, "Hold the stored heat"),
            Step(Utc(3, 22, 40), Utc(3, 23, 0), 3m, "Ended"),
            Step(Utc(3, 23, 0), Utc(3, 23, 20), 4m, "Raise slowly"));

        var input = DayPlanEarlier.Of(earlier, Now, Zone);

        Assert.NotNull(input);
        Assert.Equal("2026-12-03 22:58", input.Made);
        Assert.Equal(["Raise slowly", "Hold the stored heat"], input.Steps.Select(step => step.Reason));
        var first = input.Steps[0];
        Assert.Equal(("a1", "2026-12-04", "00:00", "00:20", 4m), (first.InstructionId, first.Date, first.Start, first.End, first.Value));
    }

    [Fact]
    public void AStepThatEndsAtMidnight_EndsAt0000_OnItsOwnDay()
    {
        var earlier = Plan(Step(Utc(3, 22, 0), Utc(3, 23, 0), 2m, "Cheap evening"));

        var step = Assert.Single(DayPlanEarlier.Of(earlier, Utc(3, 22, 30), Zone)!.Steps);

        Assert.Equal(("2026-12-03", "23:00", "00:00"), (step.Date, step.Start, step.End));
    }

    [Fact]
    public void WithNothingLeft_TheOutlookIsStillRead()
    {
        var input = DayPlanEarlier.Of(Plan(Step(Utc(3, 21, 0), Utc(3, 23, 0), 1m, "Over")), Now, Zone);

        Assert.NotNull(input);
        Assert.Equal("Outlook", input.Outlook);
        Assert.Empty(input.Steps);
    }

    [Fact]
    public void WithoutAnEarlierPlan_OrAnOldOne_ItIsLeftOut()
    {
        Assert.Null(DayPlanEarlier.Of(null, Now, Zone));
        Assert.Null(DayPlanEarlier.Of(Plan(), Utc(5, 10, 0), Zone));
    }

    static DateTimeOffset Utc(int day, int hour, int minute)
    {
        return new DateTimeOffset(2026, 12, day, hour, minute, 0, TimeSpan.Zero);
    }

    static DayPlanStep Step(DateTimeOffset start, DateTimeOffset end, decimal value, string reason)
    {
        return new DayPlanStep("a1", "number.offset", start, end, value, reason);
    }

    static DayPlan Plan(params DayPlanStep[] steps)
    {
        return new DayPlan(
            new DateOnly(2026, 12, 3), Utc(3, 21, 58), "New prices", "Outlook", [.. steps], [], [], true, "m", "prices", "adjustments");
    }
}
