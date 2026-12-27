using Grubbling.Rules;

namespace Grubbling.Economy;

// What the adjusted devices' energy cost over some days, and how well its use was timed (see EnergyDayMaker), per
// adjustment and in total. A day whose prices had gaps counts its kWh but not its cost. Pure.
public static class AdjustmentEnergy
{
    // A switch that runs in turns or waits for cheap hours draws its power while it is on, so its energy can be estimated.
    // A switch that is on when it is expensive only tells the home to use less, so its own time on says nothing.
    public static bool CanEstimate(Adjustment adjustment)
    {
        var domain = adjustment.EntityId?.Split('.')[0];
        return domain is "switch" or "input_boolean" && (adjustment.Runs is not null || adjustment.Quota is not null);
    }

    public static AdjustmentEnergyView Of(List<EnergyDay> days, Dictionary<string, string> names, List<string> withoutSensor)
    {
        var rows = days
            .GroupBy(day => day.InstructionId)
            .Select(group => RowOf(group.Key, group.ToList(), names))
            .OrderByDescending(row => row.Kwh)
            .ToList();

        var (cost, average) = Costs(days);
        return new AdjustmentEnergyView(days.Sum(day => day.Kwh), cost, average, MovedOf(cost, average), rows, withoutSensor);
    }

    static AdjustmentEnergyRow RowOf(string instructionId, List<EnergyDay> days, Dictionary<string, string> names)
    {
        var (cost, average) = Costs(days);
        var name = names.GetValueOrDefault(instructionId) ?? instructionId;
        return new AdjustmentEnergyRow(instructionId, name, days[0].EntityId, days.Sum(day => day.Kwh), cost, average, MovedOf(cost, average), days.Count,
            days.Any(day => day.Estimated));
    }

    // Only the days with prices. Null when no day had them.
    static (decimal? Cost, decimal? Average) Costs(List<EnergyDay> days)
    {
        var priced = days.Where(day => day.Cost is not null && day.AverageCost is not null).ToList();
        if (priced.Count == 0)
        {
            return (null, null);
        }

        return (priced.Sum(day => day.Cost!.Value), priced.Sum(day => day.AverageCost!.Value));
    }

    // Above zero when the energy was used in cheaper hours than the day's average.
    static decimal? MovedOf(decimal? cost, decimal? average)
    {
        return cost is null || average is null ? null : average - cost;
    }
}

// Moved is AverageCost minus Cost: what the timing was worth against the day's average price. WithoutSensor names the
// active adjustments whose device has no energy sensor, so the page can say which have no figure.
public sealed record AdjustmentEnergyView(
    decimal Kwh,
    decimal? Cost,
    decimal? AverageCost,
    decimal? Moved,
    List<AdjustmentEnergyRow> PerAdjustment,
    List<string> WithoutSensor);

public sealed record AdjustmentEnergyRow(
    string InstructionId,
    string Name,
    string EntityId,
    decimal Kwh,
    decimal? Cost,
    decimal? AverageCost,
    decimal? Moved,
    int Days,
    bool Estimated = false);
