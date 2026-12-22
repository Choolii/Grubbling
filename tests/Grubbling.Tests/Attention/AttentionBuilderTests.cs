using Microsoft.Extensions.Logging.Abstractions;
using Grubbling.Agents;
using Grubbling.Attention;
using Grubbling.Executor;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Attention;

// What the Home page's "Needs attention" card shows: recent problems, instructions that wait for an answer, and agent
// questions the user has not answered.
public sealed class AttentionBuilderTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 10, 21, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProblemsOfTheLastDay_AreShown_NewestFirst()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        await rig.LogAsync(LogKinds.Warning, "Old miss", Now.AddHours(-30));
        await rig.LogAsync(LogKinds.Warning, "Plug drew 3 W", Now.AddHours(-3));
        await rig.LogAsync(LogKinds.Ran, "Switched on", Now.AddHours(-2));
        await rig.LogAsync(LogKinds.Failed, "Home Assistant did not answer", Now.AddHours(-1));

        var view = await rig.Builder.BuildAsync(CancellationToken.None);

        Assert.Equal(["Home Assistant did not answer", "Plug drew 3 W"], view.Problems.Select(problem => problem.Message));
    }

    [Fact]
    public async Task MarkingAsSeen_HidesTheProblemsShownSoFar()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        await rig.LogAsync(LogKinds.Warning, "Plug drew 3 W", Now.AddHours(-3));
        await rig.Seen.MarkSeenAsync(Now.AddHours(-2));
        await rig.LogAsync(LogKinds.Warning, "Leaving water rose 1 °C", Now.AddHours(-1));

        var view = await rig.Builder.BuildAsync(CancellationToken.None);

        Assert.Equal(["Leaving water rose 1 °C"], view.Problems.Select(problem => problem.Message));
    }

    [Fact]
    public async Task AnInstructionWhoseDeviceANewerOneHas_IsAQuestion()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        foreach (var (id, hoursAgo) in new[] { ("older", 2), ("newer", 1) })
        {
            await rig.Instructions.SaveAsync(new Instruction
            {
                Id = id,
                Text = id,
                Status = InstructionStatus.Active,
                ActivatedUtc = Now.AddHours(-hoursAgo),
                Adjustment = new Adjustment { EntityId = "water_heater.tank" }
            });
        }

        var question = Assert.Single((await rig.Builder.BuildAsync(CancellationToken.None)).Questions);

        Assert.Equal("older", question.Title);
        Assert.Equal("It does nothing now, because \"newer\" is newer and changes the same device. Pause one of them.", question.Text);
        Assert.Equal("#instructions/all/older", question.Link);
    }

    [Fact]
    public async Task AnInstructionThatNeedsAnAnswer_IsAQuestion()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        await rig.Instructions.SaveAsync(new Instruction
        {
            Text = "Heat the water",
            Status = InstructionStatus.NeedsInfo,
            Questions = ["How hot must it be?"]
        });

        var view = await rig.Builder.BuildAsync(CancellationToken.None);

        var question = Assert.Single(view.Questions);
        Assert.Equal("instruction", question.Kind);
        Assert.Equal("How hot must it be?", question.Text);
    }

    [Fact]
    public async Task AnAgentQuestion_CountsUntilTheUserWritesBack()
    {
        using var folder = new TempDirectory();
        var rig = new Rig(folder);
        var agent = new Agent { Name = "Troubleshooter" };
        await rig.Agents.SaveAsync(agent);
        await rig.Messages.AddAsync(new AgentMessage { AgentId = agent.Id, From = AgentMessageFrom.Agent, Text = "Is the plug on?", IsQuestion = true, TimeUtc = Now.AddHours(-1) });

        var asked = await rig.Builder.BuildAsync(CancellationToken.None);
        await rig.Messages.AddAsync(new AgentMessage { AgentId = agent.Id, From = AgentMessageFrom.User, Text = "Yes", TimeUtc = Now });
        var answered = await rig.Builder.BuildAsync(CancellationToken.None);

        var question = Assert.Single(asked.Questions);
        Assert.Equal("Troubleshooter", question.Title);
        Assert.Equal($"#messages/{agent.Id}", question.Link);
        Assert.Empty(answered.Questions);
    }

    sealed class Rig
    {
        public Rig(TempDirectory folder)
        {
            var settings = TestSettings.For(folder.Folder);
            Log = new ActionLog(settings, NullLogger<ActionLog>.Instance);
            Seen = new AttentionStore(settings);
            Instructions = new InstructionStore(settings);
            Agents = new AgentStore(settings);
            Messages = new AgentMessageStore(settings);
            Builder = new AttentionBuilder(Log, Seen, Instructions, Agents, Messages, new FixedTimeProvider(Now));
        }

        public ActionLog Log { get; }

        public AttentionStore Seen { get; }

        public InstructionStore Instructions { get; }

        public AgentStore Agents { get; }

        public AgentMessageStore Messages { get; }

        public AttentionBuilder Builder { get; }

        public Task LogAsync(string kind, string message, DateTimeOffset timeUtc)
        {
            return Log.AddAsync(new LogEntry { Kind = kind, Message = message, TimeUtc = timeUtc });
        }
    }
}
