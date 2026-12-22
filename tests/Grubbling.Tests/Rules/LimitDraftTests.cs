using Grubbling.Automations;
using Grubbling.Llm;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

// A limit written in plain words is drafted by the AI, checked by code, and written as a Home Assistant automation.
public sealed class LimitDraftTests
{
    const string LimitReply = """
        {"kind":"rule","summary":"Turn the floor heat off when it has been on for more than 2 hours.","rule":{"trigger":{"type":"state","entityId":"switch.floor_heat","to":"on","forMinutes":120},"conditions":[],"actions":[{"service":"switch.turn_off","entityId":"switch.floor_heat"}]}}
        """;

    const string NightLimitReply = """
        {"kind":"rule","summary":"Keep the floor heat off from 23:00 to 06:00.","rule":{"triggers":[{"type":"time","at":"23:00"},{"type":"state","entityId":"switch.floor_heat","to":"on"}],"conditions":[{"type":"time_between","after":"23:00","before":"06:00"}],"actions":[{"service":"switch.turn_off","entityId":"switch.floor_heat"}]}}
        """;

    [Fact]
    public async Task ALimitInPlainWords_RoundTripsToAForMinutesTrigger()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, LimitReply);

        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat off when it has been on over 2 hours"), await rig.Overview.BuildAsync());

        var trigger = Assert.Single(draft.Rule!.AllTriggers);
        Assert.Equal(120, trigger.ForMinutes);
        Assert.Equal("switch.floor_heat", draft.Rule.Actions![0].EntityId);
    }

    [Fact]
    public async Task ALimitInPlainWords_IsReadyAndWritesTheWaitToTheAutomation()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, LimitReply);
        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat off when it has been on over 2 hours"), await rig.Overview.BuildAsync());
        var instruction = new Instruction { Id = "abc12345" };

        InstructionApplier.ApplyDraft(instruction, draft, await rig.Overview.BuildAsync());
        var automation = AutomationBuilder.Build(instruction, dryRun: false);

        Assert.Equal(InstructionStatus.Ready, instruction.Status);
        Assert.True(instruction.IsLimit);
        Assert.Equal(2, automation["triggers"]![0]!["for"]!["hours"]!.GetValue<int>());
    }

    [Fact]
    public async Task AnOffBetweenTwoTimes_IsTwoTriggersAndOneWindow()
    {
        using var folder = new TempDirectory();
        var rig = new InstructionRig(folder, NightLimitReply);
        var draft = await rig.Drafter.DraftAsync(rig.DraftModel, Ask("Floor heat off from 23 to 6"), await rig.Overview.BuildAsync());
        var instruction = new Instruction { Id = "abc12345" };

        InstructionApplier.ApplyDraft(instruction, draft, await rig.Overview.BuildAsync());
        var automation = AutomationBuilder.Build(instruction, dryRun: false);

        Assert.Equal(InstructionStatus.Ready, instruction.Status);
        Assert.Equal(2, automation["triggers"]!.AsArray().Count);
        Assert.Equal("time", automation["conditions"]![0]!["condition"]!.GetValue<string>());
        Assert.False(instruction.IsLimit);
    }

    static List<ChatMessage> Ask(string text)
    {
        return [ChatMessage.User(text)];
    }
}
