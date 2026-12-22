using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Reviews;

// The tank's temperature for the lessons, read from a fake Home Assistant. Only an adjustment whose device reports its own
// temperature is read, and a failed read gives no hours and a warning.
public sealed class AdjustmentTemperaturesTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    static readonly DateOnly Day = new(2026, 11, 6);

    const string TankHistory = """
        [[
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":47},"last_updated":"2026-11-06T05:10:00+00:00"},
          {"entity_id":"water_heater.tank","state":"electric","attributes":{"current_temperature":23},"last_updated":"2026-11-06T18:20:00+00:00"}
        ]]
        """;

    [Fact]
    public async Task ReadAsync_GivesTheHoursOfAWaterTank_ByItsInstructionId()
    {
        await using var rig = new PlannerRig();
        rig.SetHistory(TankHistory);

        var result = await rig.Get<AdjustmentTemperatures>().ReadAsync([Tank("abc12345")], Day, Zone, default);

        var hours = result["abc12345"];
        Assert.Equal(new HourTemperature(47m, 47m), hours["06"]);
        Assert.Equal(new HourTemperature(23m, 23m), hours["19"]);
    }

    [Fact]
    public async Task ReadAsync_LeavesOutADeviceThatReportsNoOwnTemperature()
    {
        await using var rig = new PlannerRig();
        rig.SetHistory(TankHistory);

        var result = await rig.Get<AdjustmentTemperatures>().ReadAsync([Switch("def67890")], Day, Zone, default);

        Assert.Empty(result);
    }

    // A history that cannot be read gives the adjustment no hours, so the lessons go on without them, and the review is not stopped.
    [Fact]
    public async Task ReadAsync_GivesNoHours_AndAWarning_WhenTheHistoryFails()
    {
        await using var rig = new PlannerRig();
        rig.SetHistoryFailure();

        var result = await rig.Get<AdjustmentTemperatures>().ReadAsync([Tank("abc12345")], Day, Zone, default);

        Assert.Empty(result["abc12345"]);
        Assert.Single(rig.App.Warnings.MessagesFrom(typeof(AdjustmentTemperatures).FullName!));
    }

    static Instruction Tank(string id)
    {
        return AdjustmentOn(id, "water_heater.tank");
    }

    static Instruction Switch(string id)
    {
        return AdjustmentOn(id, "switch.floor_heat");
    }

    static Instruction AdjustmentOn(string id, string entityId)
    {
        return new Instruction
        {
            Id = id,
            Text = "Heat the water when it is cheap",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = entityId,
                MinValue = 35,
                MaxValue = 60,
                Intent = "Save money"
            }
        };
    }
}
