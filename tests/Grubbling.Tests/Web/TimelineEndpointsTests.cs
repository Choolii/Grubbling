using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Executor;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The timeline over HTTP. The planner rig's clock is Friday 6 November, 11:00 local, so today is 6 November. The rig's
// review of 5 November has the score "Reviewed already.".
public sealed class TimelineEndpointsTests
{
    [Fact]
    public async Task GetTimeline_IsTodayWhenNoDayIsGiven()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/timeline");

        Assert.Equal("2026-11-06", body.GetProperty("day").GetString());
    }

    [Fact]
    public async Task GetTimeline_ReturnsTheDayAsked_WithItsScoreAndEvents()
    {
        await using var rig = new PlannerRig();
        await AddRunOnThursdayAsync(rig);
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/timeline?day=2026-11-05");

        Assert.Equal("2026-11-05", body.GetProperty("day").GetString());
        Assert.Equal("Reviewed already.", body.GetProperty("score").GetString());
        var titles = body.GetProperty("events").EnumerateArray().Select(item => item.GetProperty("title").GetString()).ToList();
        Assert.Contains("Turn on Water heater", titles);
    }

    // Today, and the 14 days before it, can be read. Anything older or later is refused.
    [Theory]
    [InlineData("2026-10-22")]
    [InlineData("2026-11-07")]
    [InlineData("yesterday")]
    public async Task GetTimeline_Returns400_ForADayOutsideTheLastFourteen(string day)
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync($"/api/timeline?day={day}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetTimeline_ReadsTheOldestDayKept()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync("/api/timeline?day=2026-10-23");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetTimelineText_IsPlainText_WithTheScoreOnTop()
    {
        await using var rig = new PlannerRig();
        await AddRunOnThursdayAsync(rig);
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync("/api/timeline/text?day=2026-11-05");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        var lines = text.Split('\n');
        Assert.Equal("Reviewed already.", lines[0]);
        Assert.Contains(lines, line => line.Contains("[action] Turn on Water heater"));
    }

    [Fact]
    public async Task GetTimelineText_Returns400_ForADayOutsideTheLastFourteen()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync("/api/timeline/text?day=2026-10-01");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // A service call on 5 November at 10:00 local, so the day has one action to read.
    static async Task AddRunOnThursdayAsync(PlannerRig rig)
    {
        await rig.Get<ActionLog>().AddAsync(new LogEntry
        {
            TimeUtc = new DateTimeOffset(2026, 11, 5, 9, 0, 0, TimeSpan.Zero),
            Kind = LogKinds.Ran,
            InstructionId = "abc12345",
            EntityId = PlannerRig.Heater,
            Service = "switch.turn_on",
            Message = "Floor heat before the shower"
        });
    }
}
