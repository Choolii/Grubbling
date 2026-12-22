using Grubbling.DayPlans;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The card's lines about an adjustment, in the home's zone. The record is the state the runner keeps.
public sealed class AdjustmentWordsTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public void AChangeInPlace_SaysWhatItIsNow_AndWhenItEnds()
    {
        var record = Record() with { AppliedValue = 20m, ReturnValue = 21m };

        Assert.Equal("Now: lowered to 20 °C until 13:00, then back to 21 °C.", AdjustmentWords.StateLine(record, Zone));
    }

    [Fact]
    public void ASkippedStep_SaysWhenAndWhy()
    {
        var record = Record() with
        {
            StepStartUtc = PlannerRig.Utc(6, 10),
            Note = "Sovrum Master is 19.8 °C, under 20 °C."
        };

        Assert.Equal("Skipped 11:00–13:00: Sovrum Master is 19.8 °C, under 20 °C.", AdjustmentWords.StateLine(record, Zone));
    }

    [Fact]
    public void AStepThatEndedEarly_SaysSoAndWhy()
    {
        var record = Record() with
        {
            StepStartUtc = PlannerRig.Utc(6, 10),
            EndedEarly = true,
            Note = "Vardagsrum has no reading."
        };

        Assert.Equal("Ended early, planned 11:00–13:00: Vardagsrum has no reading.", AdjustmentWords.StateLine(record, Zone));
    }

    [Fact]
    public void ARecordThatChangedNothingAndSkippedNothing_SaysNothing()
    {
        Assert.Null(AdjustmentWords.StateLine(Record(), Zone));
    }

    [Fact]
    public void ARaise_SaysRaised()
    {
        var record = Record() with { AppliedValue = 23m, ReturnValue = 21m };

        Assert.StartsWith("Now: raised to 23 °C", AdjustmentWords.StateLine(record, Zone));
    }

    [Fact]
    public void TheRestore_SaysWhichSettingIsBackAndWhy()
    {
        Assert.Equal("Back to 21 °C: the planned change is over.", AdjustmentWords.Restored(21m));
    }

    static AdjustmentRecord Record()
    {
        return new AdjustmentRecord
        {
            InstructionId = "abc12345",
            EntityId = "climate.heat_pump",
            StepStartUtc = PlannerRig.Utc(6, 11),
            StepEndUtc = PlannerRig.Utc(6, 12)
        };
    }
}
