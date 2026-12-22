using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Grubbling.Executor;
using Grubbling.Timeline;
using Xunit;

namespace Grubbling.Tests.Timeline;

// The agents on the timeline: one line for each finished run that was not a test, and one line for each note an agent wrote.
public sealed class TimelineAgentEventsTests
{
    static readonly DateTimeOffset Morning = new(2026, 11, 6, 5, 30, 0, TimeSpan.Zero);

    static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    [Fact]
    public void AFinishedRun_IsAnInfoLine_TitledWithTheAgentsName()
    {
        var events = TimelineAgentEvents.From([Run(summary: "Heating all night.")]);

        var item = Assert.Single(events);
        Assert.Equal("Agent Sauna watch ran", item.Title);
        Assert.Equal("Heating all night.", item.Why);
        Assert.Equal(TimelineTypes.Info, item.Type);
        Assert.Equal(TimelineTints.Info, item.Tint);
        Assert.Equal(Morning.AddSeconds(4), item.TimeUtc);
    }

    [Fact]
    public void ALongSummary_IsCutAtAWholeWord_WithAnEllipsis()
    {
        var summary = string.Join(' ', Enumerable.Repeat("word", 60));

        var item = Assert.Single(TimelineAgentEvents.From([Run(summary: summary)]));

        Assert.True(item.Why.Length <= TimelineAgentEvents.SummaryLength + 1);
        Assert.EndsWith("word…", item.Why);
    }

    [Fact]
    public void TheSummary_LosesItsMarkdownBoldAndLineBreaks()
    {
        var summary = "Updated both models.\n- **Main house:** no clear answer yet.";

        var item = Assert.Single(TimelineAgentEvents.From([Run(summary: summary)]));

        Assert.Equal("Updated both models. - Main house: no clear answer yet.", item.Why);
    }

    [Fact]
    public void AFailedRun_IsAProblemLine_WithTheReason()
    {
        var failed = Run(status: AgentRunStatus.Failed, problem: "The AI took too long to answer.");

        var item = Assert.Single(TimelineAgentEvents.From([failed]));

        Assert.Equal("Agent Sauna watch failed", item.Title);
        Assert.Equal("The AI took too long to answer.", item.Why);
        Assert.Equal(TimelineTypes.Problem, item.Type);
        Assert.Equal(TimelineTints.Bad, item.Tint);
    }

    [Fact]
    public void ATestRun_IsNotOnTheTimeline()
    {
        var events = TimelineAgentEvents.From([Run(testRun: true)]);

        Assert.Empty(events);
    }

    [Fact]
    public void TheTriggerIsKeptAsADetail()
    {
        var item = Assert.Single(TimelineAgentEvents.From([Run(trigger: "Scheduled 07:00")]));

        var detail = Assert.Single(item.Details);
        Assert.Equal("Trigger", detail.Label);
        Assert.Equal("Scheduled 07:00", detail.Value);
    }

    [Fact]
    public void ANoteOfAnAgent_IsAnInfoLine_TitledWithTheAgentsName_AndTheNoteAsWhy()
    {
        var entry = new LogEntry
        {
            TimeUtc = Morning,
            Kind = LogKinds.AgentNote,
            AgentName = "Sauna watch",
            Message = "The sauna is 18 degrees."
        };

        var item = Assert.Single(TimelineLogEvents.From([entry], Utc, new Dictionary<string, string?>()));

        Assert.Equal("Sauna watch", item.Title);
        Assert.Equal("The sauna is 18 degrees.", item.Why);
        Assert.Equal(TimelineTypes.Info, item.Type);
        Assert.Equal(TimelineTints.Info, item.Tint);
    }

    [Fact]
    public void TheBuilder_ShowsTheRunsOfTheDay_AndNoOthers()
    {
        var day = new DateOnly(2026, 11, 6);
        var sources = Sources(
            agentRuns:
            [
                Run(summary: "Today."),
                Run(summary: "Yesterday.", finished: Morning.AddDays(-1))
            ]);

        var events = TimelineBuilder.Build(day, Utc, sources);

        var item = Assert.Single(events);
        Assert.Equal("Today.", item.Why);
    }

    // The reader fills the sources from the run log, so a run that was saved shows up on the day's timeline.
    [Fact]
    public async Task TheReader_PutsASavedRunOnTheDaysTimeline()
    {
        await using var rig = new AgentRig();
        await rig.Get<AgentRunStore>().SaveAsync(Run(summary: "Heating all night."));

        var day = await rig.Get<TimelineReader>().ReadAsync(new DateOnly(2026, 11, 6), AgentRig.Zone, CancellationToken.None);

        var item = Assert.Single(day.Events, entry => entry.Type == TimelineTypes.Info);
        Assert.Equal("Agent Sauna watch ran", item.Title);
    }

    static TimelineSources Sources(List<AgentRun> agentRuns)
    {
        return new TimelineSources([], [], [], [], [], null, new Dictionary<string, string?>(), [], agentRuns);
    }

    static AgentRun Run(
        string summary = "Quiet.",
        string status = AgentRunStatus.Done,
        string? problem = null,
        bool testRun = false,
        string trigger = "Test run",
        DateTimeOffset? finished = null)
    {
        var end = finished ?? Morning.AddSeconds(4);
        return new AgentRun
        {
            AgentId = "aaaa1111",
            AgentName = "Sauna watch",
            Trigger = trigger,
            TestRun = testRun,
            StartedUtc = end.AddSeconds(-4),
            FinishedUtc = end,
            Status = status,
            Problem = problem,
            Summary = summary
        };
    }
}
