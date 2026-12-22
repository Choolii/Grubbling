using Grubbling.Agents;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentFormTests
{
    [Fact]
    public void TheTextIsTrimmed()
    {
        var agent = new Agent();
        var form = Form(name: "  Sauna watch  ", mission: "  Watch.  ", modelId: "  ");

        AgentForms.Apply(form, agent);

        Assert.Equal("Sauna watch", agent.Name);
        Assert.Equal("Watch.", agent.Mission);
        Assert.Null(agent.ModelId);
    }

    [Fact]
    public void ANumberThatIsLeftOut_KeepsTheAgentsValue()
    {
        var agent = new Agent { MaxRunsPerDay = 10, MaxToolCalls = 7, Status = AgentStatus.Paused };

        AgentForms.Apply(Form(), agent);

        Assert.Equal(10, agent.MaxRunsPerDay);
        Assert.Equal(7, agent.MaxToolCalls);
        Assert.Equal(AgentStatus.Paused, agent.Status);
    }

    [Fact]
    public void ANewAgent_KeepsTheDefaults_WhenNothingIsSent()
    {
        var agent = new Agent();

        AgentForms.Apply(Form(), agent);

        Assert.Equal(24, agent.MaxRunsPerDay);
        Assert.Equal(15, agent.MaxToolCalls);
        Assert.Equal(AgentStatus.Active, agent.Status);
    }

    [Fact]
    public void MissingLists_BecomeEmptyOnes()
    {
        var agent = new Agent();

        AgentForms.Apply(Form(), agent);

        Assert.Empty(agent.Schedule);
        Assert.Empty(agent.Tools);
        Assert.False(agent.Scope.WholeHome);
        Assert.Empty(agent.Scope.Areas);
        Assert.Empty(agent.Scope.EntityIds);
    }

    [Fact]
    public void DuplicateTools_AreKeptOnce()
    {
        var agent = new Agent();

        AgentForms.Apply(Form(tools: ["get_states", "get_states", "write_note"]), agent);

        Assert.Equal(["get_states", "write_note"], agent.Tools);
    }

    [Fact]
    public void TheScopeNamesAreTrimmed()
    {
        var agent = new Agent();
        var scope = new AgentScope { WholeHome = false, Areas = [" Bathroom "], EntityIds = [" sensor.outdoor "] };

        AgentForms.Apply(Form(scope: scope), agent);

        Assert.Equal(["Bathroom"], agent.Scope.Areas);
        Assert.Equal(["sensor.outdoor"], agent.Scope.EntityIds);
    }

    [Fact]
    public void AStatusThatIsSent_IsSet()
    {
        var agent = new Agent();

        AgentForms.Apply(Form(status: AgentStatus.Paused), agent);

        Assert.Equal(AgentStatus.Paused, agent.Status);
    }

    [Fact]
    public void CutKeepsTheStartAndMarksTheCut()
    {
        Assert.Equal("abc", AgentFormat.Cut("abc", 3));
        Assert.Equal("ab(cut)", AgentFormat.Cut("abc", 2));
    }

    static AgentForm Form(
        string? name = "Sauna watch",
        string? mission = "Watch.",
        string? modelId = null,
        AgentScope? scope = null,
        List<string>? tools = null,
        string? status = null)
    {
        return new AgentForm(name, mission, modelId, null, scope, tools, status, null, null);
    }
}
