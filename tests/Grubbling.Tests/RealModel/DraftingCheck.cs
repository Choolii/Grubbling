using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.RealModel;

// Asks a real model to draft a few plain instructions for the test home, and checks the kind and the device. Run it after a
// change to the drafting prompt, or to try a model (see CONTRIBUTING.md). The home is a fake one, so nothing real is sent.
public sealed class DraftingCheck
{
    [RealModelTheory]
    [InlineData("Turn on the floor heat (switch.floor_heat) at 06:30 every day.", RuleTypes.RuleKind, "switch.floor_heat")]
    [InlineData("Have the water hot by 06:30 every day, as cheaply as possible. The heater is switch.water_heater and needs 2 hours.", RuleTypes.GoalKind, "switch.water_heater")]
    [InlineData("Lower the heat pump climate.heat_pump when electricity is at its most expensive. Keep it between 17 and 21 degrees, and at 20 otherwise.", RuleTypes.AdjustmentKind, "climate.heat_pump")]
    [InlineData("Every time new electricity prices come, let the AI judge whether switch.boiler should be on or off.", RuleTypes.AiDecisionKind, "switch.boiler")]
    [InlineData("Unlock the garage at 07:00.", RuleTypes.QuestionsKind, null)]
    public async Task APlainInstruction_BecomesTheRightKind(string text, string kind, string? entityId)
    {
        using var folder = new TempDirectory();

        var draft = await Drafter(folder).DraftAsync(Model(), [ChatMessage.User(text)], TestHome.Create());

        Assert.Equal(kind, draft.Kind);
        Assert.Equal(entityId, EntityOf(draft));
    }

    static string? EntityOf(DraftResult draft)
    {
        return draft.Kind switch
        {
            RuleTypes.RuleKind => draft.Rule!.Actions?.FirstOrDefault()?.EntityId,
            RuleTypes.GoalKind => draft.Goal!.EntityId,
            RuleTypes.AdjustmentKind => draft.Adjustment!.EntityId,
            RuleTypes.AiDecisionKind => draft.AiDecision!.EntityId,
            _ => null
        };
    }

    static InstructionDrafter Drafter(TempDirectory folder)
    {
        var settings = TestSettings.For(folder.Folder);
        var homeAssistant = new HomeAssistantClient(
            new HttpClient(new FakeHttpHandler(HttpStatusCode.OK, "{\"time_zone\":\"Europe/Stockholm\"}")), settings);
        var clock = new HomeClock(homeAssistant, TimeProvider.System, new ZoneMemory(), NullLogger<HomeClock>.Instance);

        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var llm = new LlmClient(http, new AiUsageStore(settings, TimeProvider.System));
        return new InstructionDrafter(llm, clock, new ReviewHistory(new DayReviewStore(settings)));
    }

    static ResolvedModel Model()
    {
        return new ResolvedModel(
            "check",
            "Check",
            Read(RealModelTheoryAttribute.UrlName)!,
            Read(RealModelTheoryAttribute.KeyName),
            120,
            Read(RealModelTheoryAttribute.ModelName)!,
            null,
            null,
            null);
    }

    static string? Read(string name)
    {
        return Environment.GetEnvironmentVariable(name);
    }
}
