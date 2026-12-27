using Grubbling.Checks;
using Grubbling.Economy;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Rules;

namespace Grubbling.Web;

// The Economy tab: what the AI cost, what the goals saved and how well the adjusted devices' energy was timed, over the
// last days. It only reads.
public static class EconomyEndpoints
{
    public const int DefaultDays = 30;

    const int NameLength = 80;

    public static WebApplication MapEconomyEndpoints(this WebApplication app)
    {
        app.MapGet("/api/economy", ReadAsync);

        return app;
    }

    // days is 1 to AiUsageStore.KeepDays. The AI usage is counted in UTC days, the goal checks by their deadline.
    static async Task<IResult> ReadAsync(
        int? days,
        AiUsageStore usage,
        ProviderStore providers,
        GoalCheckStore checks,
        EnergyDayStore energy,
        HomeStore homes,
        InstructionStore instructions,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        var span = days ?? DefaultDays;
        if (span is < 1 or > AiUsageStore.KeepDays)
        {
            return Results.BadRequest(new { error = $"days must be 1 to {AiUsageStore.KeepDays}." });
        }

        var nowUtc = timeProvider.GetUtcNow();
        var firstDay = DateOnly.FromDateTime(nowUtc.UtcDateTime).AddDays(1 - span);

        var rows = (await usage.LoadAsync(ct)).Where(row => row.Day >= firstDay).ToList();
        var models = (await providers.LoadAsync(ct)).Models;
        var ai = AiCosts.Of(rows, models);

        var all = await instructions.ListAsync(ct);
        var names = NamesOf(all);

        var recent = (await checks.LoadAllAsync(ct)).Where(check => check.DeadlineUtc >= nowUtc.AddDays(-span)).ToList();
        var goals = GoalSavings.Of(recent, names);

        var energyDays = (await energy.ListAsync(ct)).Where(day => day.Day >= firstDay).ToList();
        var withoutSensor = await WithoutSensorAsync(all, homes, names, ct);
        var adjustments = AdjustmentEnergy.Of(energyDays, names, withoutSensor);

        var units = recent.Select(check => check.Unit).Concat(energyDays.Select(day => day.Unit)).ToList();
        var net = NetOf(goals.Saved, adjustments.Moved, ai.Total.Cost);
        return Results.Ok(new EconomyView(span, CurrencyOf(units), ai, goals, adjustments, net));
    }

    // What the goals saved and the timing was worth, minus what the AI cost. Null when the AI cost is unknown, or when
    // there is neither a saving nor a timing figure.
    static decimal? NetOf(decimal? saved, decimal? moved, decimal? aiCost)
    {
        if (aiCost is null || (saved is null && moved is null))
        {
            return null;
        }

        return (saved ?? 0m) + (moved ?? 0m) - aiCost;
    }

    // The currency of the prices, such as SEK from SEK/kWh. Null when nothing names a unit.
    static string? CurrencyOf(List<string?> units)
    {
        var unit = units.LastOrDefault(item => !string.IsNullOrWhiteSpace(item));
        return unit?.Replace("/kWh", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
    }

    // The names of the active adjustments whose device has no energy sensor and cannot be estimated.
    static async Task<List<string>> WithoutSensorAsync(List<Instruction> all, HomeStore homes, Dictionary<string, string> names, CancellationToken ct)
    {
        var profiles = (await homes.LoadAsync(ct)).Devices;

        return all
            .Where(instruction => instruction.Status == InstructionStatus.Active && instruction.Adjustment is not null)
            .Where(instruction => !HasFigure(instruction.Adjustment!, profiles))
            .Select(instruction => names[instruction.Id])
            .ToList();
    }

    static bool HasFigure(Adjustment adjustment, List<DeviceProfile> profiles)
    {
        var profile = profiles.FirstOrDefault(item => item.EntityId == adjustment.EntityId);
        if (profile?.EnergySensorId is not null)
        {
            return true;
        }

        return profile?.PowerKw is not null && AdjustmentEnergy.CanEstimate(adjustment);
    }

    // Each instruction's summary, or the start of its text, so the page names the goal the way the user knows it.
    static Dictionary<string, string> NamesOf(List<Instruction> all)
    {
        var names = new Dictionary<string, string>();
        foreach (var instruction in all)
        {
            var name = instruction.Summary ?? instruction.Text;
            names[instruction.Id] = name.Length <= NameLength ? name : $"{name[..NameLength]}…";
        }

        return names;
    }
}

// Net is what the goals saved plus what the adjustments' timing was worth, minus what the AI cost (see NetOf).
public sealed record EconomyView(int Days, string? Currency, AiCostsView Ai, GoalSavingsView Goals, AdjustmentEnergyView Adjustments, decimal? Net);
