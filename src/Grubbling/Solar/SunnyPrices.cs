using Grubbling.Planner;
using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Solar;

// The prices each goal was planned with in the hours when its own sun made them differ from the grid's, kept in
// sunny-prices.json. The goal checks judge a run by these, so a run in the sun is not measured against the grid's price.
// They come from the forecast, so they are what the run was expected to cost, not a reading of the panels.
public sealed class SunnyPrices(GrubblingSettings settings, TimeProvider timeProvider)
{
    // As long as the price history, which the checks put these on top of.
    static readonly TimeSpan KeepFor = TimeSpan.FromDays(3);

    readonly JsonFile<SunnyPricesFile> file = new(Path.Combine(settings.DataDirectory, "sunny-prices.json"));

    // Called with each new plan. What is over stays as it was planned then, and what is to come is replaced. A plan without
    // sun has no sunny slots, which clears the coming ones. Only a change is written, because each write wears the SD card.
    public async Task SavePlanAsync(string instructionId, PriceList prices, PlanPower? power, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        var sunny = SolarPrices.Of(prices.Slots, power).Except(prices.Slots);

        var stored = await file.LoadAsync(ct);
        var known = stored.Goals.Where(goal => goal.InstructionId == instructionId && goal.Unit == prices.Unit);
        var past = known.SelectMany(goal => goal.Slots).Where(slot => slot.EndUtc <= nowUtc && slot.EndUtc > nowUtc - KeepFor);
        var slots = past.Concat(sunny.Where(slot => slot.EndUtc > nowUtc)).ToList();

        if (slots.SequenceEqual(known.SelectMany(goal => goal.Slots)))
        {
            return;
        }

        await file.ChangeAsync(data =>
        {
            data.Goals.RemoveAll(goal => goal.InstructionId == instructionId || goal.Slots.All(slot => slot.EndUtc <= nowUtc - KeepFor));
            if (slots.Count > 0)
            {
                data.Goals.Add(new SunnyGoal(instructionId, prices.Unit, slots));
            }
        }, ct);
    }

    // The grid's prices with the goal's sunny ones in their place.
    public async Task<List<PriceSlot>> PutOnAsync(List<PriceSlot> grid, string instructionId, string? unit, CancellationToken ct)
    {
        var stored = await file.LoadAsync(ct);
        var sunny = stored.Goals
            .Where(goal => goal.InstructionId == instructionId && goal.Unit == unit)
            .SelectMany(goal => goal.Slots)
            .ToDictionary(slot => slot.StartUtc);

        return grid.Select(slot => sunny.GetValueOrDefault(slot.StartUtc) ?? slot).ToList();
    }
}

public sealed class SunnyPricesFile
{
    public List<SunnyGoal> Goals { get; set; } = [];
}

// One goal's sunny slots, sorted by start, in the unit the prices had.
public sealed record SunnyGoal(string InstructionId, string? Unit, List<PriceSlot> Slots);
