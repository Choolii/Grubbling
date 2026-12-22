using Grubbling.Llm;

namespace Grubbling.Economy;

// What the AI cost over some days: in total, per day, per use and per model. A cost is only shown when every call in it
// has a price: a model without one makes that cost unknown (null), never zero. The prices are the ones the models have
// now, so a changed price changes the past too. Pure.
public static class AiCosts
{
    const decimal Million = 1_000_000m;

    public static AiCostsView Of(List<AiUsageDay> rows, List<AiModel> models)
    {
        var prices = models.ToDictionary(model => model.Id);

        return new AiCostsView(
            Group("All", rows, prices),
            Days(rows, prices),
            GroupBy(rows, row => row.Use, prices),
            GroupBy(rows, row => row.ModelName, prices),
            PerAgent(rows, prices));
    }

    // Each agent by its id, named by its newest name, so a renamed agent stays one row.
    static List<AiCostGroup> PerAgent(List<AiUsageDay> rows, Dictionary<string, AiModel> prices)
    {
        var agentRows = rows.Where(row => row.AgentId is not null).ToList();
        var names = agentRows
            .OrderBy(row => row.Day)
            .GroupBy(row => row.AgentId!)
            .ToDictionary(group => group.Key, group => group.Last().AgentName ?? group.Key);

        return GroupBy(agentRows, row => names[row.AgentId!], prices);
    }

    static List<AiDayCost> Days(List<AiUsageDay> rows, Dictionary<string, AiModel> prices)
    {
        return rows
            .GroupBy(row => row.Day)
            .OrderBy(group => group.Key)
            .Select(group => new AiDayCost(group.Key, Group(group.Key.ToString("yyyy-MM-dd"), group.ToList(), prices)))
            .ToList();
    }

    // Largest first, so the use or model that costs most is on top.
    static List<AiCostGroup> GroupBy(List<AiUsageDay> rows, Func<AiUsageDay, string> key, Dictionary<string, AiModel> prices)
    {
        return rows
            .GroupBy(key)
            .Select(group => Group(group.Key, group.ToList(), prices))
            .OrderByDescending(group => group.PromptTokens + group.CompletionTokens)
            .ToList();
    }

    static AiCostGroup Group(string name, List<AiUsageDay> rows, Dictionary<string, AiModel> prices)
    {
        var costs = rows.Select(row => CostOf(row, prices)).ToList();
        decimal? cost = costs.Any(item => item is null) ? null : costs.Sum(item => item!.Value);

        return new AiCostGroup(
            name,
            rows.Sum(row => row.Calls),
            rows.Sum(row => row.Failed),
            rows.Sum(row => row.PromptTokens),
            rows.Sum(row => row.CompletionTokens),
            cost);
    }

    // The cost of the rows whose price is known. The others count as nothing, such as a local model that costs nothing.
    public static decimal KnownCost(List<AiUsageDay> rows, List<AiModel> models)
    {
        var prices = models.ToDictionary(model => model.Id);
        return rows.Sum(row => CostOf(row, prices) ?? 0m);
    }

    static decimal? CostOf(AiUsageDay row, Dictionary<string, AiModel> prices)
    {
        var model = prices.GetValueOrDefault(row.ModelId);
        return CostOf(row.PromptTokens, row.CompletionTokens, model);
    }

    // What one run's tokens cost. Null when the model, or the price for its tokens, is not known.
    public static decimal? CostOf(TokenUsage? usage, AiModel? model)
    {
        if (usage is null)
        {
            return null;
        }

        return CostOf(usage.PromptTokens, usage.CompletionTokens, model);
    }

    // Null when tokens were used and the model, or the price for them, is not known.
    static decimal? CostOf(long promptTokens, long completionTokens, AiModel? model)
    {
        var sent = PartOf(promptTokens, model?.PriceIn);
        var received = PartOf(completionTokens, model?.PriceOut);
        if (sent is null || received is null)
        {
            return null;
        }

        return sent + received;
    }

    static decimal? PartOf(long tokens, decimal? pricePerMillion)
    {
        if (tokens == 0)
        {
            return 0m;
        }

        return pricePerMillion is { } price ? tokens / Million * price : null;
    }
}

public sealed record AiCostsView(
    AiCostGroup Total,
    List<AiDayCost> PerDay,
    List<AiCostGroup> PerUse,
    List<AiCostGroup> PerModel,
    List<AiCostGroup> PerAgent);

public sealed record AiDayCost(DateOnly Day, AiCostGroup Usage);

public sealed record AiCostGroup(string Name, int Calls, int Failed, long PromptTokens, long CompletionTokens, decimal? Cost);
