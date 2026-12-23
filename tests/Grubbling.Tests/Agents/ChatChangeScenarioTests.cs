using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// Each change of the chat from the tool call to what the card says after it, with what can go wrong on the way.
public sealed class ChatChangeScenarioTests
{
    const string WaterHeater = "switch.water_heater";

    [Fact]
    public async Task Create_ThenSwitchOn_ThenPause_ThenRewrite()
    {
        await using var rig = Home();
        Drafts(rig, DraftReplies.WaterHeaterGoal);

        var created = await ChangeAsync(rig, "create_instruction", """{"text":"Heat the water before 06:30"}""");
        var id = (await OnlyInstructionAsync(rig)).Id;
        var on = await ChangeAsync(rig, "activate_instruction", Id(id));
        var paused = await ChangeAsync(rig, "pause_instruction", Id(id));
        Drafts(rig, DraftReplies.OneRunWaterHeaterGoal);
        var rewritten = await ChangeAsync(rig, "redraft_instruction", $$"""{"id":"{{id}}","text":"Heat the water before 07:00 in one go"}""");

        Assert.Equal($"Instruction {id} is ready, and not switched on yet. Heat the water before 06:30.", created);
        Assert.Equal($"Instruction {id} is on.", on);
        Assert.Equal($"Instruction {id} is paused.", paused);
        Assert.Contains("in one go before 07:00", rewritten);
        Assert.Equal("Heat the water before 07:00 in one go", (await OnlyInstructionAsync(rig)).Text);
    }

    [Fact]
    public async Task AQuestionAboutANewInstruction_IsToldAndAnswered()
    {
        await using var rig = Home();
        Drafts(rig, DraftReplies.OneQuestion);
        var asked = await ChangeAsync(rig, "create_instruction", """{"text":"Heat the water"}""");
        var id = (await OnlyInstructionAsync(rig)).Id;
        Drafts(rig, DraftReplies.WaterHeaterGoal);

        await AskAsync(rig, "answer_instruction", $$"""{"id":"{{id}}","answer":"The water heater"}""");
        var card = Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync());
        var answered = await ApproveAsync(rig);

        Assert.Contains("needs an answer first: Which heater do you mean?", asked);
        Assert.Contains("Question: Which heater do you mean?\n\nAnswer: The water heater", card.Details);
        Assert.Contains("is ready, and not switched on yet", answered);
    }

    // The page's API answers 200 here, with the instruction as it is after the failure.
    [Fact]
    public async Task ARuleThatHomeAssistantRefuses_IsNotSaidToBeOn()
    {
        await using var rig = Home();
        Drafts(rig, DraftReplies.FloorHeatRule);
        await ChangeAsync(rig, "create_instruction", """{"text":"Floor heat on at 06:30"}""");
        var instruction = await OnlyInstructionAsync(rig);
        rig.FailCall($"/api/config/automation/config/{instruction.AutomationId}");

        var outcome = await ChangeAsync(rig, "activate_instruction", Id(instruction.Id));

        Assert.StartsWith("It could not be switched on.", outcome);
        Assert.NotEqual(InstructionStatus.Active, (await OnlyInstructionAsync(rig)).Status);
    }

    [Fact]
    public async Task ADraftWhenTheAiFails_SaysSo()
    {
        await using var rig = Home();
        rig.ReplyWithStatus(System.Net.HttpStatusCode.InternalServerError, "{}");

        var outcome = await ChangeAsync(rig, "create_instruction", """{"text":"Heat the water"}""");

        Assert.StartsWith("It did not work.", outcome);
        Assert.Empty(await rig.Get<InstructionStore>().ListAsync());
    }

    [Theory]
    [InlineData("pause_instruction", InstructionStatus.Paused, "nothing to pause")]
    [InlineData("activate_instruction", InstructionStatus.Active, "already on")]
    [InlineData("activate_instruction", InstructionStatus.NeedsInfo, "needs an answer first: Which one?")]
    [InlineData("activate_instruction", InstructionStatus.Invalid, "cannot be switched on: No such device.")]
    [InlineData("redraft_instruction", InstructionStatus.Active, "pause it first")]
    [InlineData("answer_instruction", InstructionStatus.Ready, "no question to answer")]
    public async Task AChangeThatCannotWork_GetsNoCard(string tool, string status, string expected)
    {
        await using var rig = Home();
        var instruction = new Instruction { Text = "Heat the water", Status = status, Questions = ["Which one?"], Problems = ["No such device."] };
        await rig.Get<InstructionStore>().SaveAsync(instruction);

        var answer = await AskAsync(rig, tool, $$"""{"id":"{{instruction.Id}}","text":"New","answer":"This"}""");

        Assert.Contains(expected, answer);
        Assert.Empty(await rig.Get<AgentActionStore>().ListPendingAsync());
    }

    [Fact]
    public async Task ClearOverride_EndsIt_AndNeedsOneToEnd()
    {
        await using var rig = Home();
        var overrides = rig.Get<OverrideTracker>();
        var before = await AskAsync(rig, "clear_override", $$"""{"entityId":"{{WaterHeater}}"}""");
        await overrides.StartOverrideAsync(WaterHeater, rig.Time.Now.AddHours(3));

        var outcome = await ChangeAsync(rig, "clear_override", $$"""{"entityId":"{{WaterHeater}}"}""");

        Assert.Contains("no manual override now", before);
        Assert.Equal("Done.", outcome);
        Assert.False(await overrides.IsOverriddenAsync(WaterHeater, rig.Time.Now));
    }

    [Fact]
    public async Task RunAgent_TellsWhatTheAgentSaid()
    {
        await using var rig = Home();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        rig.Replies(FakeLlm.ToolReply("The sauna is cold.", 1, 1));

        Assert.Equal("Sauna watch says: The sauna is cold.", await ChangeAsync(rig, "run_agent", Id(agent.Id)));
    }

    [Fact]
    public async Task RunAgent_ThatFails_OrIsBusy_SaysSo()
    {
        await using var rig = Home();
        var agent = AgentRig.WholeHomeAgent("get_states");
        await rig.SaveAgentAsync(agent);
        rig.ReplyWithStatus(System.Net.HttpStatusCode.InternalServerError, "{}");

        var failed = await ChangeAsync(rig, "run_agent", Id(agent.Id));
        rig.Get<AgentQueue>().TryReserve(agent.Id);
        var busy = await ChangeAsync(rig, "run_agent", Id(agent.Id));

        Assert.StartsWith("Sauna watch did not finish.", failed);
        Assert.Equal("It did not work. This agent is already running or waiting to run.", busy);
    }

    [Fact]
    public async Task RemakeDayPlan_WithNothingToPlan_SaysWhy()
    {
        await using var rig = Home();

        Assert.Contains("There is nothing to plan", await ChangeAsync(rig, "remake_day_plan", "{}"));
    }

    [Fact]
    public async Task TheCardSaysThatDryRunSwitchesNothing()
    {
        await using var rig = Home(settings => settings.DryRun = true);
        Drafts(rig, DraftReplies.WaterHeaterGoal);
        await ChangeAsync(rig, "create_instruction", """{"text":"Heat the water before 06:30"}""");

        await AskAsync(rig, "activate_instruction", Id((await OnlyInstructionAsync(rig)).Id));

        var card = Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync());
        Assert.Contains("Dry run is on, so no device is switched.", card.Details);
    }

    [Fact]
    public async Task TwoApprovalsAtTheSameTime_MakeOneChange()
    {
        await using var rig = Home();
        await AskAsync(rig, "add_home_note", """{"text":"Guests on Friday"}""");
        var id = Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync()).Id;
        using var client = rig.App.CreateClient();

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.PostAsync($"/api/agents/actions/{id}/approve", null)));

        Assert.Single((await rig.Get<Grubbling.HomeModel.HomeStore>().LoadAsync()).Notes);
    }

    [Fact]
    public async Task AnIgnoredCardFromAnEarlierRun_DoesNotHoldBackTheNext()
    {
        await using var rig = Home();
        await AskAsync(rig, "remake_day_plan", "{}", "run0001");
        await AskAsync(rig, "add_home_note", """{"text":"Guests on Friday"}""", "run0002");
        var note = (await rig.Get<AgentActionStore>().ListPendingAsync()).Single(item => item.RunId == "run0002");

        await rig.App.CreateClient().PostAsync($"/api/agents/actions/{note.Id}/approve", null);

        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
    }

    // The user approves while Grubbling answers something else. It goes on when that is done.
    [Fact]
    public async Task AnApprovalWhileGrubblingIsBusy_IsTakenUpAfterTheRun()
    {
        await using var rig = Home();
        await AskAsync(rig, "add_home_note", """{"text":"Guests on Friday"}""");
        var queue = rig.Get<AgentQueue>();
        queue.TryReserve(MainAgent.Id);
        var started = rig.Time.Now;
        rig.Time.Now += TimeSpan.FromSeconds(5);

        await ApproveAsync(rig);
        var whileBusy = queue.Waiting;
        queue.Release(MainAgent.Id);
        await rig.Get<AgentChatRuns>().QueueIfUnansweredAsync(MainAgent.Id, started, CancellationToken.None);

        Assert.Equal(0, whileBusy);
        Assert.Equal(1, queue.Waiting);
    }

    [Fact]
    public async Task ARestart_ClosesAChangeThatWasCutOff_AndLeavesTheRest()
    {
        await using var rig = Home();
        await AskAsync(rig, "add_home_note", """{"text":"Guests on Friday"}""");
        await AskAsync(rig, "remake_day_plan", "{}");
        var requests = rig.Get<AgentActionStore>();
        var note = (await requests.ListPendingAsync()).Single(item => item.Service == "add_home_note");
        await requests.AnswerAsync(note.Id, AgentActionStatus.Approved);

        await requests.CloseInterruptedAsync("Restarted.");

        Assert.Equal("Restarted.", (await requests.GetAsync(note.Id))!.Outcome);
        Assert.Single(await requests.ListPendingAsync());
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(60, 0)]
    public async Task ARestart_AnswersAMessageThatIsStillNew(int minutesOld, int runs)
    {
        await using var rig = Home();
        await rig.Get<AgentMessageStore>().AddAsync(new AgentMessage
        {
            AgentId = MainAgent.Id,
            From = AgentMessageFrom.User,
            Text = "Is the heater on?",
            TimeUtc = rig.Time.Now.AddMinutes(-minutesOld)
        });

        await rig.Get<AgentChatRuns>().ResumeAsync(CancellationToken.None);

        Assert.Equal(runs, rig.Get<AgentQueue>().Waiting);
    }

    // The worker itself, as the app starts it: it closes what was cut off, and Grubbling then tells the user.
    [Fact]
    public async Task TheWorker_TellsTheUserAboutAChangeThatWasCutOff()
    {
        await using var rig = Home();
        await AskAsync(rig, "add_home_note", """{"text":"Guests on Friday"}""");
        var requests = rig.Get<AgentActionStore>();
        await requests.AnswerAsync((await requests.ListPendingAsync()).Single().Id, AgentActionStatus.Approved);
        rig.Replies(FakeLlm.ToolReply("The restart stopped the note.", 1, 1));
        var settings = rig.Get<GrubblingSettings>();
        settings.ExecutorEnabled = true;
        using var worker = new AgentWorker(
            rig.App.Services.GetRequiredService<IServiceScopeFactory>(), rig.Get<AgentQueue>(), requests, settings, NullLogger<AgentWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        var messages = rig.Get<AgentMessageStore>();
        for (var tries = 0; tries < 200 && (await messages.ListAsync(MainAgent.Id)).Count == 0; tries++)
        {
            await Task.Delay(50);
        }

        await worker.StopAsync(CancellationToken.None);

        Assert.Equal("The restart stopped the note.", Assert.Single(await messages.ListAsync(MainAgent.Id)).Text);
    }

    static AgentRig Home(Action<GrubblingSettings>? changeSettings = null)
    {
        var rig = new AgentRig(changeSettings: changeSettings);
        rig.SetEntity(WaterHeater, "off", null, ("friendly_name", "Water heater"));
        rig.SetEntity("switch.floor_heat", "off", null, ("friendly_name", "Floor heating"));
        return rig;
    }

    static void Drafts(AgentRig rig, string draft)
    {
        rig.Replies(FakeLlm.Completions(draft));
    }

    static string Id(string id)
    {
        return $$"""{"id":"{{id}}"}""";
    }

    static async Task<Instruction> OnlyInstructionAsync(AgentRig rig)
    {
        return Assert.Single(await rig.Get<InstructionStore>().ListAsync());
    }

    static Task<string> AskAsync(AgentRig rig, string tool, string arguments, string runId = "run0001")
    {
        var agent = MainAgent.Build();
        var context = new AgentToolContext(agent, AgentRig.Zone, runId, false, new Dictionary<string, string>());
        return rig.Get<AgentToolbox>().FindFor(agent, tool)!.RunAsync(AgentSchema.Parse(arguments), context, CancellationToken.None);
    }

    // Asks, approves on the page, and returns what the card says then.
    static async Task<string> ChangeAsync(AgentRig rig, string tool, string arguments)
    {
        var answer = await AskAsync(rig, tool, arguments);
        Assert.Contains("must press Approve", answer);
        return await ApproveAsync(rig);
    }

    static async Task<string> ApproveAsync(AgentRig rig)
    {
        var id = Assert.Single(await rig.Get<AgentActionStore>().ListPendingAsync()).Id;
        using var client = rig.App.CreateClient();
        var response = await client.PostAsync($"/api/agents/actions/{id}/approve", null);
        response.EnsureSuccessStatusCode();
        var chat = await client.GetFromJsonAsync<JsonElement>($"/api/agents/{MainAgent.Id}/messages");
        return chat.GetProperty("changes").EnumerateArray().Single(change => change.GetProperty("id").GetString() == id).GetProperty("outcome").GetString()!;
    }
}
