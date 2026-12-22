using System.Text.Json;
using Grubbling.DayPlans;
using Grubbling.Planner;
using Grubbling.Reviews;

namespace Grubbling.Agents;

// Today's and tomorrow's hourly prices, with the lowest, highest and median of each day. The same numbers the day plan reads.
public sealed class GetPricesTool(PriceSource prices, TimeProvider timeProvider) : IAgentTool
{
    public string Name => "get_prices";

    public string Description => "Get today's and tomorrow's electricity prices by hour, with the lowest, highest and median.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""{ "type": "object", "properties": {} }""");

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var list = await prices.ReadAsync(ct);
        if (list is null)
        {
            return AgentAnswer.Json(new { days = Array.Empty<object>(), note = "No price sensor is set." });
        }

        if (list.ReadFailed)
        {
            return AgentAnswer.Json(new { days = Array.Empty<object>(), note = "The price sensor did not answer, so there are no prices now." });
        }

        var today = ReviewClock.LocalDay(timeProvider.GetUtcNow(), context.Zone);
        var days = DayPlanPrices.Days(list, context.Zone, today)
            .Where(day => day.Date <= today.AddDays(1))
            .ToList();

        return AgentAnswer.Json(new
        {
            unit = list.Unit,
            days,
            note = days.Count == 0 ? "No prices are out yet." : null
        });
    }
}
