using Grubbling.Economy;
using Grubbling.Llm;
using Xunit;

namespace Grubbling.Tests.Economy;

public sealed class AiCostsTests
{
    static readonly DateOnly Monday = new(2026, 11, 2);

    static readonly AiModel Priced = new() { Id = "m1", Model = "gpt-priced", PriceIn = 1m, PriceOut = 2m };

    static readonly AiModel Unpriced = new() { Id = "m2", Model = "gpt-free" };

    [Fact]
    public void Cost_IsTheSum_WhenEveryModelHasPrices()
    {
        // Two million tokens in at 1 and half a million out at 2 is 3.
        var rows = new List<AiUsageDay> { Row(Monday, "Draft", Priced, 2_000_000, 500_000) };

        var view = AiCosts.Of(rows, [Priced]);

        Assert.Equal(3m, view.Total.Cost);
    }

    [Fact]
    public void Cost_IsNull_WhenAModelWithoutPriceUsedTokens()
    {
        var rows = new List<AiUsageDay> { Row(Monday, "Draft", Unpriced, 100, 10) };

        var view = AiCosts.Of(rows, [Unpriced]);

        Assert.Null(view.Total.Cost);
    }

    [Fact]
    public void Cost_IsNull_WhenOnlyOneOfTheTwoPricesIsKnown()
    {
        var onlyIn = new AiModel { Id = "m3", Model = "half-priced", PriceIn = 1m };
        var rows = new List<AiUsageDay> { Row(Monday, "Draft", onlyIn, 100, 10) };

        var view = AiCosts.Of(rows, [onlyIn]);

        Assert.Null(view.Total.Cost);
    }

    [Fact]
    public void Cost_IsNull_WhenTheModelWasDeletedAndUsedTokens()
    {
        var rows = new List<AiUsageDay> { Row(Monday, "Draft", Unpriced, 100, 10) };

        var view = AiCosts.Of(rows, []);

        Assert.Null(view.Total.Cost);
    }

    [Fact]
    public void Cost_IsZero_WhenNoTokensWereUsed_EvenWithoutAPrice()
    {
        var rows = new List<AiUsageDay> { Row(Monday, "Review", Unpriced, 0, 0) };

        var view = AiCosts.Of(rows, [Unpriced]);

        Assert.Equal(0m, view.Total.Cost);
    }

    [Fact]
    public void PerUseAndPerModel_GroupTheRows_LargestFirst()
    {
        var rows = new List<AiUsageDay>
        {
            Row(Monday, "Draft", Priced, 1000, 100, calls: 10, failed: 1),
            Row(Monday, "Draft", Unpriced, 500, 50, calls: 2),
            Row(Monday, "Plan", Priced, 100, 10, calls: 5)
        };

        var view = AiCosts.Of(rows, [Priced, Unpriced]);

        Assert.Equal(["Draft", "Plan"], view.PerUse.Select(group => group.Name));
        Assert.Equal(12, view.PerUse[0].Calls);
        Assert.Equal(1, view.PerUse[0].Failed);
        Assert.Null(view.PerUse[0].Cost);

        Assert.Equal(["gpt-priced", "gpt-free"], view.PerModel.Select(group => group.Name));
        Assert.Equal(15, view.PerModel[0].Calls);
        Assert.Equal(1100, view.PerModel[0].PromptTokens);
        Assert.Null(view.PerModel[1].Cost);
    }

    [Fact]
    public void PerDay_IsOldestFirst_OneEntryPerDay()
    {
        var rows = new List<AiUsageDay>
        {
            Row(Monday.AddDays(1), "Draft", Priced, 100, 10, calls: 3),
            Row(Monday, "Draft", Priced, 100, 10, calls: 4)
        };

        var view = AiCosts.Of(rows, [Priced]);

        Assert.Equal([Monday, Monday.AddDays(1)], view.PerDay.Select(day => day.Day));
        Assert.Equal(4, view.PerDay[0].Usage.Calls);
        Assert.Equal(3, view.PerDay[1].Usage.Calls);
    }

    [Fact]
    public void PerAgent_HasOneRowPerAgent_NamedByItsNewestName()
    {
        var oldName = Row(Monday, "Agent", Priced, 1_000_000, 0);
        oldName.AgentId = "a1";
        oldName.AgentName = "Heat";
        var newName = Row(Monday.AddDays(1), "Agent", Priced, 1_000_000, 0);
        newName.AgentId = "a1";
        newName.AgentName = "Heat model";
        var plan = Row(Monday, "Plan", Priced, 1_000_000, 0);

        var view = AiCosts.Of([oldName, newName, plan], [Priced]);

        var agent = Assert.Single(view.PerAgent);
        Assert.Equal("Heat model", agent.Name);
        Assert.Equal(2, agent.Calls);
        Assert.Equal(2m, agent.Cost);
    }

    static AiUsageDay Row(DateOnly day, string use, AiModel model, long promptTokens, long completionTokens, int calls = 1, int failed = 0)
    {
        return new AiUsageDay
        {
            Day = day,
            Use = use,
            ModelId = model.Id,
            ModelName = model.Model,
            Calls = calls,
            Failed = failed,
            PromptTokens = promptTokens,
            CompletionTokens = completionTokens
        };
    }
}
