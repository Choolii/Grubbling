using System.Globalization;
using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents.Cron;

public sealed class CronDueTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // 2026-11-06 is a Friday. 2026-11-07 is a Saturday.
    [Fact]
    public void EveryFifteenMinutes_IsDueOnTheQuarterHours()
    {
        var due = DueClocks("*/15 * * * *", Local(2026, 11, 6, 6, 0), 60);

        Assert.Equal(["06:00", "06:15", "06:30", "06:45"], due);
    }

    [Fact]
    public void AWeekdayFilter_IsDueOnFridayAndNotOnSaturday()
    {
        const string expression = "0 6 * * 1-5";

        Assert.True(CronDue.IsDue(expression, Local(2026, 11, 6, 6, 0), Zone));
        Assert.False(CronDue.IsDue(expression, Local(2026, 11, 7, 6, 0), Zone));
    }

    // The planner's pass can come a few seconds into the minute. The minute is what counts.
    [Fact]
    public void ASecondOfTheMinute_DoesNotChangeTheAnswer()
    {
        Assert.True(CronDue.IsDue("0 6 * * *", Local(2026, 11, 6, 6, 0).AddSeconds(40), Zone));
    }

    // A pass that came late skipped 06:15. The next pass looks back to the last one, so the run is not lost.
    [Fact]
    public void ALatePass_StillFindsTheMinuteItSkipped()
    {
        var lastPass = Local(2026, 11, 6, 6, 14);
        var latePass = Local(2026, 11, 6, 6, 16);

        Assert.True(CronDue.IsDue("*/15 * * * *", latePass, Zone, lastPass));
    }

    // The same pass, with nothing skipped between: 06:16 follows 06:15, so the 06:15 run is not found a second time.
    [Fact]
    public void ANormalPass_DoesNotFindTheRunBefore()
    {
        Assert.False(CronDue.IsDue("*/15 * * * *", Local(2026, 11, 6, 6, 16), Zone, Local(2026, 11, 6, 6, 15)));
    }

    [Fact]
    public void AnExpressionThatDoesNotParse_IsNeverDue()
    {
        Assert.False(CronDue.IsDue("not cron", Local(2026, 11, 6, 6, 0), Zone));
    }

    // Spring in Europe/Stockholm: on 2026-03-29 the clock goes from 02:00 to 03:00. The README says Cronos moves a daily run
    // that falls in the gap to the next valid time, so "30 2 * * *" runs once that day, at 03:00. No run is lost.
    [Fact]
    public void Spring_ADailyRunInTheGap_RunsOnceAtTheNextValidTime()
    {
        var due = DueClocks("30 2 * * *", Local(2026, 3, 29, 0, 0), 300);

        Assert.Equal(["03:00"], due);
    }

    // The day after the change, the run is back at its own time.
    [Fact]
    public void Spring_TheDayAfter_RunsAtItsOwnTime()
    {
        var due = DueClocks("30 2 * * *", Local(2026, 3, 30, 0, 0), 300);

        Assert.Equal(["02:30"], due);
    }

    // Spring, an interval: the quarter hours from 02:00 to 02:45 do not exist. Each one of them is moved to the next valid
    // time, so the minutes after the gap come back at 03:00 and the run that was due in the gap is not lost.
    [Fact]
    public void Spring_AnIntervalAcrossTheGap_KeepsEveryRunOutsideIt()
    {
        var due = DueClocks("*/15 * * * *", Local(2026, 3, 29, 1, 0), 240);

        Assert.Equal(
            ["01:00", "01:15", "01:30", "01:45", "03:00", "03:15", "03:30", "03:45", "04:00", "04:15", "04:30", "04:45", "05:00", "05:15", "05:30", "05:45"],
            due);
    }

    // Autumn in Europe/Stockholm: on 2026-10-25 the clock goes back from 03:00 to 02:00, so 02:00 to 03:00 happens twice.
    // A daily run in that hour is not doubled. The README says Cronos gives a daily expression once, in the first pass.
    [Fact]
    public void Autumn_ADailyRunInTheRepeatedHour_RunsOnce()
    {
        var due = DueClocks("30 2 * * *", new DateTimeOffset(2026, 10, 24, 22, 0, 0, TimeSpan.Zero), 300);

        Assert.Equal(["02:30"], due);
    }

    // Autumn, an interval: the README says an interval expression is not skipped in the repeated hour. Cronos gives each
    // quarter hour of both passes, so the hour runs eight times, as Vixie cron does.
    [Fact]
    public void Autumn_AnIntervalInTheRepeatedHour_RunsInBothPasses()
    {
        var start = new DateTimeOffset(2026, 10, 24, 23, 0, 0, TimeSpan.Zero);

        var due = DueClocks("*/15 * * * *", start, 180);

        Assert.Equal(
            ["01:00", "01:15", "01:30", "01:45", "02:00", "02:15", "02:30", "02:45", "02:00", "02:15", "02:30", "02:45"],
            due);
    }

    // Walks the minutes from the start, as the scheduler does once a minute, and labels each due minute with the home's clock.
    static List<string> DueClocks(string expression, DateTimeOffset start, int minutes)
    {
        var due = new List<string>();
        for (var minute = 0; minute < minutes; minute++)
        {
            var now = start.AddMinutes(minute);
            if (CronDue.IsDue(expression, now, Zone))
            {
                due.Add(TimeZoneInfo.ConvertTime(now, Zone).ToString("HH:mm", CultureInfo.InvariantCulture));
            }
        }

        return due;
    }

    static DateTimeOffset Local(int year, int month, int day, int hour, int minute)
    {
        var local = new DateTime(year, month, day, hour, minute, 0);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local));
    }
}
