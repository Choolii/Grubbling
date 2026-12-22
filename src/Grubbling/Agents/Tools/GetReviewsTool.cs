using System.Globalization;
using System.Text.Json;
using Grubbling.Reviews;

namespace Grubbling.Agents;

// The score and the AI's note for the newest days. The reviews describe the home as a whole, so they are not cut by scope.
public sealed class GetReviewsTool(DayReviewStore store) : IAgentTool
{
    public const int MaxDays = 7;

    public string Name => "get_reviews";

    public string Description => "Get the score and the AI note of the newest daily reviews.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""
        {
          "type": "object",
          "properties": {
            "days": { "type": "integer", "minimum": 1, "maximum": 7 }
          },
          "required": ["days"]
        }
        """);

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var days = AgentArguments.Int(arguments, "days");
        if (days is null || days is < 1 or > MaxDays)
        {
            return AgentAnswer.Error($"days must be a number from 1 to {MaxDays}.");
        }

        var data = await store.LoadAsync(ct);
        var newest = data.Days
            .OrderByDescending(review => review.Day)
            .Take(days.Value)
            .Select(review => new
            {
                day = review.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                score = review.Score,
                note = review.AiNote
            })
            .ToList();

        return AgentAnswer.Json(new { reviews = newest });
    }
}
