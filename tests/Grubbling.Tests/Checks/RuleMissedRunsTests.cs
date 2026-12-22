using Grubbling.Checks;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Checks;

public sealed class RuleMissedRunsTests
{
    // 2026-11-06 is a Friday, and 2026-11-07 a Saturday.
    static readonly DateTime Friday = new(2026, 11, 6);

    [Fact]
    public void FindsTheTriggerTime_WhenItsDeadlineIsInsideTheSpan()
    {
        var found = RuleMissedRuns.TriggerTimesWhoseDeadlineFellIn(TimeTrigger("06:30"), Friday.AddHours(6).AddMinutes(30), Friday.AddHours(6).AddMinutes(36));

        Assert.Equal([Friday.AddHours(6).AddMinutes(30)], found);
    }

    [Fact]
    public void FindsNothing_WhenTheDeadlineWasBeforeTheSpan()
    {
        var found = RuleMissedRuns.TriggerTimesWhoseDeadlineFellIn(TimeTrigger("06:30"), Friday.AddHours(6).AddMinutes(36), Friday.AddHours(6).AddMinutes(40));

        Assert.Empty(found);
    }

    [Fact]
    public void IncludesADeadlineAtTheEnd_AndNotOneAtTheStart()
    {
        // The span is (from, to]. The deadline at 06:35 belongs to the span that ends there, and to no other.
        var first = RuleMissedRuns.TriggerTimesWhoseDeadlineFellIn(TimeTrigger("06:30"), Friday.AddHours(6).AddMinutes(30), Friday.AddHours(6).AddMinutes(35));
        var second = RuleMissedRuns.TriggerTimesWhoseDeadlineFellIn(TimeTrigger("06:30"), Friday.AddHours(6).AddMinutes(35), Friday.AddHours(6).AddMinutes(40));

        Assert.Single(first);
        Assert.Empty(second);
    }

    [Fact]
    public void FindsATriggerTime_WhoseDeadlineIsAfterMidnight()
    {
        // The trigger is at 00:02 on Saturday, and its deadline at 00:07 falls in the span that crosses midnight.
        var found = RuleMissedRuns.TriggerTimesWhoseDeadlineFellIn(
            TimeTrigger("00:02"),
            Friday.AddHours(23).AddMinutes(59),
            Friday.AddDays(1).AddMinutes(8));

        Assert.Equal([Friday.AddDays(1).AddMinutes(2)], found);
    }

    [Fact]
    public void FindsNothing_OnADayTheRuleDoesNotRun()
    {
        var trigger = TimeTrigger("06:30");
        trigger.Days = ["sat"];

        var found = RuleMissedRuns.TriggerTimesWhoseDeadlineFellIn(trigger, Friday.AddHours(6).AddMinutes(30), Friday.AddHours(6).AddMinutes(36));

        Assert.Empty(found);
    }

    [Fact]
    public void FindsNothing_WhenTheTimeDoesNotParse()
    {
        var found = RuleMissedRuns.TriggerTimesWhoseDeadlineFellIn(TimeTrigger("6:30"), Friday.AddHours(6).AddMinutes(30), Friday.AddHours(6).AddMinutes(36));

        Assert.Empty(found);
    }

    static RuleTrigger TimeTrigger(string at)
    {
        return new RuleTrigger { Type = RuleTypes.Time, At = at };
    }
}
