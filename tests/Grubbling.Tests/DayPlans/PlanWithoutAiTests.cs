using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The AI does not answer at midnight, in the middle of a night's pre-heating.
public sealed class PlanWithoutAiTests
{
    const string Failure = "The AI did not answer within 90 s.";

    static readonly DateTimeOffset Midnight = PlannerRig.Utc(6, 23);

    static readonly DateOnly NewDay = new(2026, 11, 7);

    static readonly DayPlanStep Over = Step("a", -60, 0);
    static readonly DayPlanStep UnderWay = Step("a", -20, 20);
    static readonly DayPlanStep Later = Step("a", 20, 300);
    static readonly DayPlanStep OfAnother = Step("b", 20, 300);

    [Fact]
    public void WhatIsLeftOfThePlan_GoesOn()
    {
        var plan = Make(Last(Over, UnderWay, Later, OfAnother), Instruction("a", 1), Instruction("b", 1));

        Assert.Equal([UnderWay, Later, OfAnother], plan.Steps);
        Assert.Equal(NewDay, plan.Day);
        Assert.False(plan.FromAi);
        Assert.Single(plan.Watch);
        Assert.Equal($"{Failure} The plan before it goes on until there is a new one.", plan.Outlook);
    }

    [Fact]
    public void AnInstructionThatWasEditedOrPaused_LosesItsSteps()
    {
        Assert.Equal([OfAnother], Make(Last(UnderWay, OfAnother), Instruction("a", 2), Instruction("b", 1)).Steps);
        Assert.Equal([UnderWay], Make(Last(UnderWay, OfAnother), Instruction("a", 1)).Steps);
    }

    // The new key is saved with the kept plan, so an edited instruction's steps must stay away the next time too.
    [Fact]
    public void ASecondMissedAnswer_KeepsTheSameSteps()
    {
        Instruction[] active = [Instruction("a", 2), Instruction("b", 1)];

        Assert.Equal([OfAnother], Make(Make(Last(UnderWay, OfAnother), active), active).Steps);
    }

    [Fact]
    public void WithNothingLeft_NothingIsAdjusted()
    {
        foreach (var last in new[] { null, Last(Over) })
        {
            var plan = Make(last, Instruction("a", 1));

            Assert.Empty(plan.Steps);
            Assert.Empty(plan.Watch);
            Assert.Equal($"{Failure} Nothing is adjusted until the next plan.", plan.Outlook);
        }
    }

    [Fact]
    public void AStepThatBeganYesterday_IsNotLoggedAsTomorrow()
    {
        var plan = Make(Last(UnderWay), Instruction("a", 1));

        Assert.Equal("23:40–00:20", Assert.Single(DayPlanLog.Details(plan, TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm"))).Label);
    }

    static DayPlan Make(DayPlan? last, params Instruction[] active)
    {
        List<Instruction> list = [.. active];
        var facts = new DayPlanFacts(Midnight, NewDay, "prices", DayPlanKeys.Adjustments(list), null);
        return PlanWithoutAi.Make("New day", facts, last, list, Failure);
    }

    static DayPlan Last(params DayPlanStep[] steps)
    {
        List<DayPlanWatch> watch = [new("sensor.living_room", 20.5m, null, "Near its limit")];
        return new DayPlan(NewDay.AddDays(-1), Midnight.AddHours(-8), "New prices", "A cheap night.", [.. steps], [], watch, true, "Test AI", "prices", "a:1|b:1");
    }

    static DayPlanStep Step(string instructionId, int fromMinute, int toMinute)
    {
        return new DayPlanStep(instructionId, "number.offset", Midnight.AddMinutes(fromMinute), Midnight.AddMinutes(toMinute), 3, "Cheap night");
    }

    static Instruction Instruction(string id, int version)
    {
        return new Instruction { Id = id, Text = id, Version = version, Status = InstructionStatus.Active, Adjustment = new Adjustment { EntityId = "number.offset" } };
    }
}
