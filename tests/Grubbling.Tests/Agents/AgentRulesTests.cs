using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentRulesTests
{
    static readonly HashSet<string> Tools = ["find_entities", "get_states", "write_note"];

    static readonly HashSet<string> Models = ["model-a1"];

    [Fact]
    public void AValidAgent_HasNoProblem()
    {
        Assert.Null(AgentRules.FindProblem(Valid(), Tools, Models));
    }

    [Fact]
    public void AnAgentWithNoSchedule_IsFine_BecauseItRunsWhenAskedFor()
    {
        var agent = Valid();
        agent.Schedule = [];

        Assert.Null(AgentRules.FindProblem(agent, Tools, Models));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ANameMustNotBeBlank(string name)
    {
        var agent = Valid();
        agent.Name = name;

        Assert.Equal("Give the agent a name.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void ANameIsAtMost60Characters()
    {
        var agent = Valid();
        agent.Name = new string('n', 61);

        Assert.Equal("The name is at most 60 characters.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void A60CharacterNameIsFine()
    {
        var agent = Valid();
        agent.Name = new string('n', 60);

        Assert.Null(AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void AMissionMustNotBeBlank()
    {
        var agent = Valid();
        agent.Mission = " ";

        Assert.Equal("Write what the agent should do.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void AMissionIsAtMost2000Characters()
    {
        var agent = Valid();
        agent.Mission = new string('m', 2001);

        Assert.Equal("The mission is at most 2000 characters.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void ANamedModelMustExist()
    {
        var agent = Valid();
        agent.ModelId = "gone0001";

        Assert.Equal("The model is not one of the AI models. Pick one from the list.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void NoModelMeansTheDraftingModel_AndIsFine()
    {
        var agent = Valid();
        agent.ModelId = null;

        Assert.Null(AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void AScheduleHasAtMostSixTimes()
    {
        var agent = Valid();
        agent.Schedule = Enumerable.Range(0, 7).Select(hour => new AgentSchedule { At = $"{hour:00}:00" }).ToList();

        Assert.Equal("A schedule has at most 6 times.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void SixTimesIsFine()
    {
        var agent = Valid();
        agent.Schedule = Enumerable.Range(0, 6).Select(hour => new AgentSchedule { At = $"{hour:00}:00" }).ToList();

        Assert.Null(AgentRules.FindProblem(agent, Tools, Models));
    }

    [Theory]
    [InlineData("6:30")]
    [InlineData("24:00")]
    [InlineData("07.00")]
    public void EachTimeMustBeHhMm(string at)
    {
        var agent = Valid();
        agent.Schedule = [new AgentSchedule { At = at }];

        Assert.Equal($"'{at}' is not a time. Use HH:mm, such as 07:00.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void ADayMustBeAKnownDay()
    {
        var agent = Valid();
        agent.Schedule = [new AgentSchedule { At = "07:00", Days = ["mon", "funday"] }];

        Assert.Equal("'funday' is not a day. Use mon, tue, wed, thu, fri, sat or sun.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void AnEmptyListOfDaysIsAProblem_BecauseItWouldMeanNoDay()
    {
        var agent = Valid();
        agent.Schedule = [new AgentSchedule { At = "07:00", Days = [] }];

        Assert.Equal("Pick at least one day, or leave days out to run every day.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void ADayNameIsCheckedTheSameWayAsARule()
    {
        // The rule checks decide, so a day that a rule refuses is refused here too.
        var agent = Valid();
        agent.Schedule = [new AgentSchedule { At = "07:00", Days = ["Mon"] }];

        Assert.Equal("'Mon' is not a day. Use mon, tue, wed, thu, fri, sat or sun.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void TheScopeMustSeeSomething()
    {
        var agent = Valid();
        agent.Scope = new AgentScope();

        Assert.Equal(
            "Pick the whole home, or at least one room or device for the agent to see.",
            AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void ARoomOrDeviceInTheScopeMustHaveAName()
    {
        var agent = Valid();
        agent.Scope = new AgentScope { EntityIds = ["sensor.outdoor", " "] };

        Assert.Equal("A room or a device in the scope has no name.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void ARoomIsEnoughForTheScope()
    {
        var agent = Valid();
        agent.Scope = new AgentScope { Areas = ["Bathroom"] };

        Assert.Null(AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void AnUnknownToolIsRefused()
    {
        var agent = Valid();
        agent.Tools = ["get_states", "launch_rocket"];

        Assert.Equal("'launch_rocket' is not a tool. Pick from the list of tools.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void AnAgentWithNoToolsIsFine()
    {
        var agent = Valid();
        agent.Tools = [];

        Assert.Null(AgentRules.FindProblem(agent, Tools, Models));
    }

    [Theory]
    [InlineData("active")]
    [InlineData("paused")]
    public void TheStatusIsActiveOrPaused(string status)
    {
        var agent = Valid();
        agent.Status = status;

        Assert.Null(AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void AnyOtherStatusIsRefused()
    {
        var agent = Valid();
        agent.Status = "running";

        Assert.Equal("The status must be active or paused.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(97)]
    public void RunsPerDayStayBetween1And96(int runs)
    {
        var agent = Valid();
        agent.MaxRunsPerDay = runs;

        Assert.Equal("Runs per day must be between 1 and 96.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(96)]
    public void RunsPerDayAtTheEdgesAreFine(int runs)
    {
        var agent = Valid();
        agent.MaxRunsPerDay = runs;

        Assert.Null(AgentRules.FindProblem(agent, Tools, Models));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    public void ToolCallsPerRunStayBetween1And30(int calls)
    {
        var agent = Valid();
        agent.MaxToolCalls = calls;

        Assert.Equal("Tool calls per run must be between 1 and 30.", AgentRules.FindProblem(agent, Tools, Models));
    }

    [Fact]
    public void TheFirstProblemIsTheOneReported()
    {
        var agent = Valid();
        agent.Name = "";
        agent.Mission = "";

        Assert.Equal("Give the agent a name.", AgentRules.FindProblem(agent, Tools, Models));
    }

    static readonly HashSet<string> ToolsWithNotify = ["find_entities", "get_states", "write_note", "notify"];

    [Fact]
    public void AnAgentWithNotifyTargets_IsFine()
    {
        var agent = Valid();
        agent.Tools = ["get_states", "notify"];
        agent.NotifyTargets = ["notify.mobile_app_pixel"];

        Assert.Null(AgentRules.FindProblem(agent, ToolsWithNotify, Models));
    }

    [Fact]
    public void WhenNotifyIsATool_ATargetIsNeeded()
    {
        var agent = Valid();
        agent.Tools = ["get_states", "notify"];
        agent.NotifyTargets = [];

        Assert.Equal("Pick who gets the agent's notifications.", AgentRules.FindProblem(agent, ToolsWithNotify, Models));
    }

    [Fact]
    public void WithoutNotifyATool_NoTargetIsFine()
    {
        var agent = Valid();
        agent.NotifyTargets = [];

        Assert.Null(AgentRules.FindProblem(agent, ToolsWithNotify, Models));
    }

    [Fact]
    public void AtMostFiveTargets()
    {
        var agent = Valid();
        agent.Tools = ["notify"];
        agent.NotifyTargets = ["notify.a", "notify.b", "notify.c", "notify.d", "notify.e", "notify.f"];

        Assert.Equal("An agent can notify at most 5 services.", AgentRules.FindProblem(agent, ToolsWithNotify, Models));
    }

    [Theory]
    [InlineData("switch.turn_on")]
    [InlineData("notify.")]
    [InlineData("pixel")]
    public void EachTargetIsANotifyService(string target)
    {
        var agent = Valid();
        agent.NotifyTargets = [target];

        Assert.Equal($"'{target}' is not a notify service. Pick one from the list.", AgentRules.FindProblem(agent, ToolsWithNotify, Models));
    }

    static Agent Valid()
    {
        return new Agent
        {
            Name = "Sauna watch",
            Mission = "Watch the sauna heater.",
            ModelId = "model-a1",
            Schedule = [new AgentSchedule { At = "07:00", Days = null }],
            Scope = new AgentScope { WholeHome = true },
            Tools = ["get_states"],
            Status = AgentStatus.Active,
            MaxRunsPerDay = 24,
            MaxToolCalls = 15
        };
    }
}
