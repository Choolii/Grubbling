using Grubbling.DayPlans;
using Grubbling.Rules;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// A quota's period, what is left, and when the switch must run so the period does not end short.
public sealed class QuotaProgressTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // Friday 4 December 2026, 12:00 in Stockholm.
    static readonly DateTimeOffset Now = new(2026, 12, 4, 11, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AWeek_RunsMondayToMonday_InLocalTime()
    {
        var period = QuotaProgress.PeriodOf(Now, Zone, 7);

        Assert.Equal(new DateTimeOffset(2026, 11, 29, 23, 0, 0, TimeSpan.Zero), period.StartUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 6, 23, 0, 0, TimeSpan.Zero), period.EndUtc);
    }

    [Fact]
    public void ADay_RunsMidnightToMidnight()
    {
        var period = QuotaProgress.PeriodOf(Now, Zone, 1);

        Assert.Equal(new DateTimeOffset(2026, 12, 3, 23, 0, 0, TimeSpan.Zero), period.StartUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 23, 0, 0, TimeSpan.Zero), period.EndUtc);
    }

    [Fact]
    public void WithTimeToSpare_TheSwitchNeedNotRun()
    {
        var period = QuotaProgress.PeriodOf(Now, Zone, 7);
        var record = new QuotaRecord { InstructionId = "q", PeriodStartUtc = period.StartUtc, Done = 10m };

        var status = QuotaProgress.StatusOf(Charger(), period, record, Now);

        Assert.Equal((10m, 30m, false, false), (status.Done, status.Left, status.Reached, status.MustRunNow));
        Assert.Equal(3m, status.HoursNeeded);
    }

    [Fact]
    public void CloseToTheEnd_TheSwitchMustRun()
    {
        var period = QuotaProgress.PeriodOf(Now, Zone, 7);
        var record = new QuotaRecord { InstructionId = "q", PeriodStartUtc = period.StartUtc, Done = 10m };

        // Three hours are needed, plus the margin, and only four are left.
        var status = QuotaProgress.StatusOf(Charger(), period, record, period.EndUtc.AddHours(-4));

        Assert.True(status.MustRunNow);
    }

    [Fact]
    public void ARecordOfAnEarlierPeriod_CountsAsNothingDone()
    {
        var period = QuotaProgress.PeriodOf(Now, Zone, 7);
        var record = new QuotaRecord { InstructionId = "q", PeriodStartUtc = period.StartUtc.AddDays(-7), Done = 40m };

        var status = QuotaProgress.StatusOf(Charger(), period, record, Now);

        Assert.Equal((0m, 40m, false), (status.Done, status.Left, status.Reached));
    }

    [Fact]
    public void TheMeterRise_IsCounted_AndAResetCountsItsNewReading()
    {
        var period = QuotaProgress.PeriodOf(Now, Zone, 7);
        var record = QuotaCounter.Next("q", Charger(), period, null, 100m, false, Now);
        record = QuotaCounter.Next("q", Charger(), period, record, 112.5m, false, Now);
        record = QuotaCounter.Next("q", Charger(), period, record, 2m, false, Now);

        Assert.Equal(14.5m, record.Done);
        Assert.Equal(2m, record.LastMeter);
    }

    [Fact]
    public void Hours_CountTheTimeOn_WithLongGapsCut()
    {
        var quota = new AdjustmentQuota { Amount = 6, Unit = QuotaUnits.Hours, EveryDays = 1 };
        var period = QuotaProgress.PeriodOf(Now, Zone, 1);
        var record = QuotaCounter.Next("q", quota, period, null, null, true, Now);
        record = QuotaCounter.Next("q", quota, period, record, null, true, Now.AddMinutes(3));
        record = QuotaCounter.Next("q", quota, period, record, null, true, Now.AddMinutes(63));
        record = QuotaCounter.Next("q", quota, period, record, null, false, Now.AddMinutes(64));

        Assert.Equal(8m / 60m, Math.Round(record.Done, 6), 6);
        Assert.Null(record.LastSeenOnUtc);
    }

    [Fact]
    public void ANewPeriod_StartsTheCountAgain()
    {
        var period = QuotaProgress.PeriodOf(Now, Zone, 7);
        var old = new QuotaRecord { InstructionId = "q", PeriodStartUtc = period.StartUtc.AddDays(-7), Done = 30m, LastMeter = 500m };

        var record = QuotaCounter.Next("q", Charger(), period, old, 505m, false, Now);

        Assert.Equal((period.StartUtc, 5m), (record.PeriodStartUtc, record.Done));
    }

    [Fact]
    public void TheCard_SaysWhatIsDone_AndUntilWhen()
    {
        var period = QuotaProgress.PeriodOf(Now, Zone, 7);
        var record = new QuotaRecord { InstructionId = "q", PeriodStartUtc = period.StartUtc, Done = 12.44m };

        var line = QuotaWords.Progress(QuotaProgress.StatusOf(Charger(), period, record, Now), Charger(), Zone);

        Assert.Equal("12.4 of 40 kWh done, until Mon 7 Dec 00:00.", line);
    }

    static AdjustmentQuota Charger()
    {
        return new AdjustmentQuota { Amount = 40, Unit = QuotaUnits.Kwh, EveryDays = 7, MeterSensorId = "sensor.charger_energy", PerHour = 10 };
    }
}
