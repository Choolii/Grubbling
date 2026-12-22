using Grubbling.DayPlans;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// The AI's day plan, read and cut by code. A missing step field is kept for the checks, so it is struck there.
public sealed class DayPlanReaderTests
{
    [Fact]
    public void Read_GivesTheOutlookStepsAndWatch_ForAGoodAnswer()
    {
        var reply = """
            {"outlook":"Expensive at noon.",
             "steps":[{"instructionId":"abc12345","date":"2026-11-06","start":"12:00","end":"13:00","value":18,"reason":"Dearest hour"}],
             "watch":[{"entityId":"sensor.vardagsrum","below":20.5,"reason":"Guard"}]}
            """;

        var plan = DayPlanReader.Read(reply, out var problem);

        Assert.NotNull(plan);
        Assert.Equal(string.Empty, problem);
        Assert.Equal("Expensive at noon.", plan.Outlook);
        var step = Assert.Single(plan.Steps);
        Assert.Equal("abc12345", step.InstructionId);
        Assert.Equal("2026-11-06", step.Date);
        Assert.Equal("12:00", step.Start);
        Assert.Equal("13:00", step.End);
        Assert.Equal(18m, step.Value);
        Assert.Equal("Dearest hour", step.Reason);
        var watch = Assert.Single(plan.Watch);
        Assert.Equal("sensor.vardagsrum", watch.EntityId);
        Assert.Equal(20.5m, watch.Below);
    }

    [Fact]
    public void Read_AcceptsAnEmptyPlan()
    {
        var plan = DayPlanReader.Read("""{"outlook":"A flat day.","steps":[],"watch":[]}""", out _);

        Assert.NotNull(plan);
        Assert.Empty(plan.Steps);
        Assert.Empty(plan.Watch);
    }

    [Fact]
    public void Read_ReadsAnAnswerInACodeFence()
    {
        var reply = "```json\n{\"outlook\":\"Flat.\"}\n```";

        var plan = DayPlanReader.Read(reply, out _);

        Assert.Equal("Flat.", plan!.Outlook);
    }

    [Fact]
    public void Read_ReturnsNullWithTheReason_WhenTheReplyIsEmpty()
    {
        var plan = DayPlanReader.Read("   ", out var problem);

        Assert.Null(plan);
        Assert.Equal("the reply is empty", problem);
    }

    [Fact]
    public void Read_ReturnsNullWithTheReason_WhenTheAnswerIsNotJson()
    {
        var plan = DayPlanReader.Read("The day is flat.", out var problem);

        Assert.Null(plan);
        Assert.NotEqual(string.Empty, problem);
    }

    [Fact]
    public void Read_ReturnsNullWithTheReason_WhenTheOutlookIsMissing()
    {
        var plan = DayPlanReader.Read("""{"steps":[]}""", out var problem);

        Assert.Null(plan);
        Assert.Equal("outlook needs a short text", problem);
    }

    [Fact]
    public void Read_CutsTheOutlookTo300Characters_AndEachReasonTo200()
    {
        var reply = $"{{\"outlook\":\"{new string('o', 400)}\",\"steps\":[{{\"instructionId\":\"abc12345\",\"reason\":\"{new string('r', 300)}\"}}]}}";

        var plan = DayPlanReader.Read(reply, out _);

        Assert.Equal(DayPlanReader.MaxOutlookLength, plan!.Outlook.Length);
        Assert.Equal(DayPlanReader.MaxReasonLength, Assert.Single(plan.Steps).Reason.Length);
    }

    [Fact]
    public void Read_KeepsAStepWithAMissingField_SoTheChecksCanStrikeIt()
    {
        var plan = DayPlanReader.Read("""{"outlook":"Fine.","steps":[{"start":"12:00","end":"13:00"}]}""", out _);

        var step = Assert.Single(plan!.Steps);
        Assert.Null(step.InstructionId);
        Assert.Null(step.Value);
        Assert.Equal(string.Empty, step.Reason);
    }

    [Fact]
    public void Read_DropsAnEmptyEntryInTheSteps()
    {
        var plan = DayPlanReader.Read("""{"outlook":"Fine.","steps":[null,{"instructionId":"abc12345"}]}""", out _);

        Assert.Equal(["abc12345"], plan!.Steps.Select(step => step.InstructionId));
    }

    [Fact]
    public void Read_ReadsThePeriods_ForAGoodAnswer()
    {
        var reply = """{"outlook":"Expensive morning.","periods":[{"date":"2026-11-06","start":"07:00","end":"09:00","kind":"expensive"}]}""";

        var plan = DayPlanReader.Read(reply, out _);

        var period = Assert.Single(plan!.Periods);
        Assert.Equal("2026-11-06", period.Date);
        Assert.Equal("07:00", period.Start);
        Assert.Equal("09:00", period.End);
        Assert.Equal("expensive", period.Kind);
    }

    [Fact]
    public void Read_GivesNoPeriods_WhenTheListIsMissing()
    {
        var plan = DayPlanReader.Read("""{"outlook":"A flat day.","steps":[],"watch":[]}""", out _);

        Assert.Empty(plan!.Periods);
    }
}
