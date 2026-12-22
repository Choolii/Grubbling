using Grubbling.Agents;
using Grubbling.Economy;
using Grubbling.Llm;

namespace Grubbling.Web;

// One run in an agent's list: what the profile shows in a row, with what it cost. The steps are left out; the run's own
// page reads them.
public sealed record AgentRunRow(
    string Id,
    string Trigger,
    bool TestRun,
    DateTimeOffset StartedUtc,
    DateTimeOffset FinishedUtc,
    string Status,
    string Summary,
    string? ModelName,
    TokenUsage? Usage,
    decimal? Cost)
{
    public static List<AgentRunRow> ListOf(List<AgentRun> runs, List<AiModel> models)
    {
        var rows = new List<AgentRunRow>();
        foreach (var run in runs)
        {
            var cost = AiCosts.CostOf(run.Usage, ModelOf(run, models));
            rows.Add(new AgentRunRow(
                run.Id, run.Trigger, run.TestRun, run.StartedUtc, run.FinishedUtc,
                run.Status, run.Summary, run.ModelName, run.Usage, cost));
        }

        return rows;
    }

    // A run from before 0.40 has no model id. Its model name finds the model then, but only when one model has that name.
    static AiModel? ModelOf(AgentRun run, List<AiModel> models)
    {
        if (run.ModelId is not null)
        {
            return models.FirstOrDefault(model => model.Id == run.ModelId);
        }

        var named = models.Where(model => model.Model == run.ModelName).ToList();
        return named.Count == 1 ? named[0] : null;
    }
}
