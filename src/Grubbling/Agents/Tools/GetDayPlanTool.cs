using System.Text.Json;
using Grubbling.DayPlans;

namespace Grubbling.Agents;

// The newest day plan: its outlook, the steps and the watch items about the scope. Times are local to the home.
public sealed class GetDayPlanTool(DayPlanStore store) : IAgentTool
{
    public string Name => "get_day_plan";

    public string Description => "Get the newest day plan: outlook, planned steps and what it watches, in local time.";

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters { get; } = AgentSchema.Parse("""{ "type": "object", "properties": {} }""");

    public async Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        var plan = await store.LoadAsync(ct);
        if (plan is null)
        {
            return AgentAnswer.Json(new { note = "No day plan has been made yet." });
        }

        var steps = plan.Steps
            .Where(step => context.Covers(step.EntityId))
            .Select(step => new
            {
                instructionId = step.InstructionId,
                entityId = step.EntityId,
                start = AgentFormat.Local(step.StartUtc, context.Zone),
                end = AgentFormat.Local(step.EndUtc, context.Zone),
                value = step.Value,
                reason = step.Reason
            })
            .ToList();

        var watch = plan.Watch
            .Where(item => context.Covers(item.EntityId))
            .Select(item => new { entityId = item.EntityId, below = item.Below, above = item.Above, reason = item.Reason })
            .ToList();

        return AgentAnswer.Json(new
        {
            madeAt = AgentFormat.Local(plan.MadeAtUtc, context.Zone),
            outlook = plan.Outlook,
            steps,
            watch
        });
    }
}
