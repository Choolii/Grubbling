using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Mcp;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The changes from the chat with Grubbling: a tool call only makes a card, the user's approval makes the change once, and
// Grubbling then goes on.
public sealed class ChatChangeTests
{
    const string NoteArguments = """{"text":"The hall light is for guests"}""";

    [Fact]
    public async Task CallingTheTool_ChangesNothing_AndMakesACard()
    {
        await using var rig = new AgentRig();

        var answer = await AskAsync(rig, "add_home_note", NoteArguments);

        Assert.Contains("must press Approve", answer);
        Assert.Empty((await rig.Get<HomeStore>().LoadAsync()).Notes);
        var card = await CardAsync(rig);
        Assert.Equal("Add a note about the home", card.GetProperty("title").GetString());
        Assert.Equal("The hall light is for guests", card.GetProperty("details").GetString());
        Assert.Equal("pending", card.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Approve_MakesTheChangeOnce_WritesItOnTheTimeline_AndGoesOn()
    {
        await using var rig = new AgentRig();
        await AskAsync(rig, "add_home_note", NoteArguments);

        var first = await AnswerAsync(rig, "approve");
        var second = await AnswerAsync(rig, "approve");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("The hall light is for guests", Assert.Single((await rig.Get<HomeStore>().LoadAsync()).Notes).Text);
        Assert.Single(await rig.Get<ActionLog>().ListAsync(50), entry => entry.Kind == LogKinds.ChatChange);
        Assert.Equal("Done.", (await CardAsync(rig)).GetProperty("outcome").GetString());

        var next = await rig.Get<AgentQueue>().NextChatAsync(CancellationToken.None);
        Assert.Equal(AgentChatRuns.ApprovedTrigger, next.Trigger);
    }

    [Fact]
    public async Task Reject_DoesNothing_AndStartsNoRun()
    {
        await using var rig = new AgentRig();
        await AskAsync(rig, "add_home_note", NoteArguments);

        await AnswerAsync(rig, "reject");

        Assert.Empty((await rig.Get<HomeStore>().LoadAsync()).Notes);
        Assert.Equal("rejected", (await CardAsync(rig)).GetProperty("status").GetString());
        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);
    }

    [Fact]
    public async Task ACardThatWaitedTooLong_CannotBeApproved()
    {
        await using var rig = new AgentRig();
        await AskAsync(rig, "add_home_note", NoteArguments);
        rig.Time.Now += ChatChangeTool.Lifetime;

        var answer = await AnswerAsync(rig, "approve");

        Assert.Equal(HttpStatusCode.Conflict, answer.StatusCode);
        Assert.Empty((await rig.Get<HomeStore>().LoadAsync()).Notes);
        Assert.Equal("expired", (await CardAsync(rig)).GetProperty("status").GetString());
    }

    // The user approved what the card said. A new draft with the same text is not that.
    [Fact]
    public async Task AnInstructionThatChangedAfterTheCard_IsNotTouched()
    {
        await using var rig = new AgentRig();
        var id = await SaveInstructionAsync(rig, InstructionStatus.Active);
        await AskAsync(rig, "pause_instruction", $$"""{"id":"{{id}}"}""");
        var instruction = await rig.Get<InstructionStore>().GetAsync(id);
        instruction!.Goal = new Goal();
        await rig.Get<InstructionStore>().SaveAsync(instruction);

        await AnswerAsync(rig, "approve");

        Assert.Equal(InstructionStatus.Active, (await rig.Get<InstructionStore>().GetAsync(id))!.Status);
        Assert.Contains("has changed since", (await CardAsync(rig)).GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Approve_PausesTheInstruction_AndTheCardShowedItsText()
    {
        await using var rig = new AgentRig();
        var id = await SaveInstructionAsync(rig, InstructionStatus.Active);
        await AskAsync(rig, "pause_instruction", $$"""{"id":"{{id}}"}""");
        Assert.Contains("Keep the floor warm.", (await CardAsync(rig)).GetProperty("details").GetString());

        await AnswerAsync(rig, "approve");

        Assert.Equal(InstructionStatus.Paused, (await rig.Get<InstructionStore>().GetAsync(id))!.Status);
        Assert.Contains("is now paused", (await CardAsync(rig)).GetProperty("outcome").GetString());
    }

    // The page's own check refuses it, and the card says why.
    [Fact]
    public async Task AChangeThatIsRefused_SaysWhy()
    {
        await using var rig = new AgentRig();
        await AskAsync(rig, "clear_override", """{"entityId":"switch.floor"}""");

        await AnswerAsync(rig, "approve");

        Assert.StartsWith("It did not work.", (await CardAsync(rig)).GetProperty("outcome").GetString());
    }

    [Theory]
    [InlineData("pause_instruction", """{"id":"nothing1"}""")]
    [InlineData("run_agent", """{"id":"nothing1"}""")]
    [InlineData("create_instruction", "{}")]
    [InlineData("add_home_note", """{"text":"  "}""")]
    public async Task AWrongArgument_IsAnsweredWithAnError_AndMakesNoCard(string tool, string arguments)
    {
        await using var rig = new AgentRig();

        var answer = await AskAsync(rig, tool, arguments);

        Assert.Contains("\"error\"", answer);
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    // The card must show all that is sent, so an argument it does not show is dropped.
    [Fact]
    public async Task AnArgumentTheCardDoesNotShow_IsNotKept()
    {
        await using var rig = new AgentRig();

        await AskAsync(rig, "create_instruction", """{"text":"Heat the floor","providerId":"secret"}""");

        var request = Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync());
        Assert.Equal(["text"], request.Data!.Keys);
    }

    [Fact]
    public async Task TheSameChange_IsAskedForOnce()
    {
        await using var rig = new AgentRig();
        await AskAsync(rig, "add_home_note", NoteArguments);

        var again = await AskAsync(rig, "add_home_note", NoteArguments);

        Assert.Contains("already has a card", again);
        Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    [Fact]
    public async Task GrubblingGoesOn_OnlyWhenEveryCardIsAnswered()
    {
        await using var rig = new AgentRig();
        await AskAsync(rig, "add_home_note", NoteArguments);
        await AskAsync(rig, "remake_day_plan", "{}");
        var client = rig.App.CreateClient();
        var ids = (await rig.Get<AgentActionStore>().ListPendingAsync()).OrderBy(item => item.Title).Select(item => item.Id).ToList();

        await client.PostAsync($"/api/agents/actions/{ids[0]}/approve", null);
        var afterFirst = rig.Get<AgentQueue>().Waiting;
        await client.PostAsync($"/api/agents/actions/{ids[1]}/reject", null);

        Assert.Equal(0, afterFirst);
        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
    }

    // The next run is told what became of the change, and that the card started it.
    [Fact]
    public async Task TheRunAfterAnApproval_IsToldTheOutcome()
    {
        await using var rig = new AgentRig();
        await AskAsync(rig, "add_home_note", NoteArguments);
        await AnswerAsync(rig, "approve");
        rig.Replies(FakeLlm.ToolReply("The note is saved.", 1, 1));

        await rig.Get<AgentChatRuns>().RunAsync(MainAgent.Id, CancellationToken.None, AgentChatRuns.ApprovedTrigger);

        var prompt = rig.LastRequest().GetProperty("messages")[0].GetProperty("content").GetString();
        Assert.Contains("approved by the user. Done.", prompt);
        Assert.Contains("Started by: The user approved a change", prompt);
        Assert.Equal("The note is saved.", (await rig.Get<AgentMessageStore>().ListAsync(MainAgent.Id)).Last().Text);
    }

    [Fact]
    public async Task TheHomeTab_ListsTheCard()
    {
        await using var rig = new AgentRig();
        await AskAsync(rig, "add_home_note", NoteArguments);

        var waiting = await rig.App.CreateClient().GetFromJsonAsync<JsonElement>("/api/agents/actions");

        Assert.Equal("Grubbling", waiting[0].GetProperty("agentName").GetString());
        Assert.Contains("The hall light is for guests", waiting[0].GetProperty("what").GetString());
    }

    static Task<string> AskAsync(AgentRig rig, string tool, string arguments)
    {
        var agent = MainAgent.Build();
        return rig.Get<AgentToolbox>().FindFor(agent, tool)!.RunAsync(AgentSchema.Parse(arguments), rig.Context(agent), CancellationToken.None);
    }

    // Answers the only card there is.
    static async Task<HttpResponseMessage> AnswerAsync(AgentRig rig, string answer)
    {
        var id = (await CardAsync(rig)).GetProperty("id").GetString();
        return await rig.App.CreateClient().PostAsync($"/api/agents/actions/{id}/{answer}", null);
    }

    static async Task<JsonElement> CardAsync(AgentRig rig)
    {
        var chat = await rig.App.CreateClient().GetFromJsonAsync<JsonElement>($"/api/agents/{MainAgent.Id}/messages");
        return Assert.Single(chat.GetProperty("changes").EnumerateArray());
    }

    static async Task<string> SaveInstructionAsync(AgentRig rig, string status)
    {
        var instruction = new Instruction { Text = "Keep the floor warm.", Status = status };
        await rig.Get<InstructionStore>().SaveAsync(instruction);
        return instruction.Id;
    }
}
