using Grubbling.Agents;
using Grubbling.Llm;
using Grubbling.Web;
using Xunit;

namespace Grubbling.Tests.Web;

public sealed class AgentRunRowTests
{
    static readonly AiModel Priced = new() { Id = "m1", Model = "gpt-priced", PriceIn = 1m, PriceOut = 2m };

    static readonly AiModel Unpriced = new() { Id = "m2", Model = "gpt-free" };

    [Fact]
    public void ListOf_PricesARun_ByItsModelId()
    {
        var run = Run("m1", "gpt-priced", new TokenUsage(1_000_000, 500_000));

        var row = AgentRunRow.ListOf([run], [Priced, Unpriced]).Single();

        Assert.Equal(2m, row.Cost);
    }

    [Fact]
    public void ListOf_LeavesTheCostUnknown_ForAModelWithoutAPrice()
    {
        var run = Run("m2", "gpt-free", new TokenUsage(1000, 100));

        var row = AgentRunRow.ListOf([run], [Priced, Unpriced]).Single();

        Assert.Null(row.Cost);
    }

    [Fact]
    public void ListOf_FindsAnOldRunsModel_ByItsName()
    {
        var run = Run(null, "gpt-priced", new TokenUsage(1_000_000, 0));

        var row = AgentRunRow.ListOf([run], [Priced]).Single();

        Assert.Equal(1m, row.Cost);
    }

    [Fact]
    public void ListOf_LeavesTheCostUnknown_WhenTwoModelsShareTheName()
    {
        var twin = new AiModel { Id = "m3", Model = "gpt-priced", PriceIn = 5m, PriceOut = 5m };
        var run = Run(null, "gpt-priced", new TokenUsage(1_000_000, 0));

        var row = AgentRunRow.ListOf([run], [Priced, twin]).Single();

        Assert.Null(row.Cost);
    }

    static AgentRun Run(string? modelId, string modelName, TokenUsage usage)
    {
        return new AgentRun { AgentId = "a1", ModelId = modelId, ModelName = modelName, Usage = usage, Summary = "Fine." };
    }
}
