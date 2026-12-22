using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.Executor;

public sealed class TickWindowTests
{
    static readonly DateTime Friday = new(2026, 11, 6);

    [Fact]
    public void Advance_ReturnsNothing_WhenNoZoneIsKnownYet()
    {
        var window = new TickWindow();

        Assert.Null(window.Advance(null));
    }

    [Fact]
    public void Advance_ReturnsNothing_OnTheFirstTick_ThatOnlySetsTheStart()
    {
        var window = new TickWindow();

        Assert.Null(window.Advance(Friday.AddHours(6)));
    }

    [Fact]
    public void Advance_ReturnsTheWindowSinceTheLastTick()
    {
        var window = new TickWindow();
        window.Advance(Friday.AddHours(6).AddMinutes(29).AddSeconds(50));

        var span = window.Advance(Friday.AddHours(6).AddMinutes(30).AddSeconds(5));

        Assert.Equal((Friday.AddHours(6).AddMinutes(29).AddSeconds(50), Friday.AddHours(6).AddMinutes(30).AddSeconds(5)), span);
    }

    [Fact]
    public void Advance_ClampsTheStart_ToFifteenMinutesBack_AfterAStall()
    {
        // A stalled Pi wakes at 08:30. The 06:30 rule must not fire now, because it is far too late to be useful.
        var window = new TickWindow();
        window.Advance(Friday.AddHours(6));

        var span = window.Advance(Friday.AddHours(8).AddMinutes(30));

        Assert.NotNull(span);
        Assert.Equal(Friday.AddHours(8).AddMinutes(15), span.Value.From);
        var rule = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" };
        Assert.Empty(RuleMissedRuns.TriggerTimesWhoseDeadlineFellIn(rule, span.Value.From, span.Value.To));
    }

    [Fact]
    public void Advance_KeepsTheLastTime_WhenNoZoneIsKnownForATick()
    {
        // The zone was unknown for a tick, so the last good time stays. The next window still starts from it.
        var window = new TickWindow();
        window.Advance(Friday.AddHours(6));
        window.Advance(null);

        var span = window.Advance(Friday.AddHours(6).AddMinutes(1));

        Assert.Equal(Friday.AddHours(6), span!.Value.From);
    }

    [Fact]
    public void Advance_DoesNotMoveBackward_WhenTheClockGoesBack()
    {
        // After a fall-back the clock reads 02:00 again. The start must stay at 02:59:50, so the repeated hour cannot fire anything.
        var window = new TickWindow();
        window.Advance(Friday.AddHours(2).AddMinutes(59).AddSeconds(45));
        window.Advance(Friday.AddHours(2).AddMinutes(59).AddSeconds(50));

        window.Advance(Friday.AddHours(2));
        var later = window.Advance(Friday.AddHours(2).AddSeconds(15));

        Assert.Equal(Friday.AddHours(2).AddMinutes(59).AddSeconds(50), later!.Value.From);
    }

    [Fact]
    public void A_0230_rule_fires_once_across_the_2026_10_25_fall_back_in_Stockholm()
    {
        // At 03:00 CEST on 2026-10-25 the clock goes back to 02:00 CET. Every 15 seconds of real time is checked
        // here, with local time converted from UTC the way the app does it.
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
        var trigger = new RuleTrigger { Type = RuleTypes.Time, At = "02:30" };
        var window = new TickWindow();
        var fires = 0;

        var start = new DateTimeOffset(2026, 10, 25, 0, 0, 0, TimeSpan.Zero);
        for (var utc = start; utc <= start.AddHours(2.5); utc = utc.AddSeconds(15))
        {
            var local = TimeZoneInfo.ConvertTime(utc, zone).DateTime;
            var span = window.Advance(local);
            if (span is { } checkedSpan)
            {
                fires += RuleMissedRuns.TriggerTimesWhoseDeadlineFellIn(trigger, checkedSpan.From, checkedSpan.To).Count;
            }
        }

        Assert.Equal(1, fires);
    }
}
