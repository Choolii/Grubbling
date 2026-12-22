using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Reviews;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Web;

// The daily reviews over HTTP. The planner rig's clock is Friday 6 November, 11:00 local, so yesterday is 5 November.
public sealed class ReviewEndpointsTests
{
    const string NoteReply = """{"note":"The water heater was ready.","suggestions":[]}""";

    [Fact]
    public async Task GetReviews_ReturnsTheDays_NewestFirst()
    {
        await using var rig = new PlannerRig();
        PlannerRig.WriteReviews(rig.App, new ReviewData
        {
            Days = [Day(new DateOnly(2026, 11, 3)), Day(new DateOnly(2026, 11, 5))]
        });
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/reviews?days=14");

        var days = body.GetProperty("days").EnumerateArray().Select(day => day.GetProperty("day").GetString()).ToList();
        Assert.Equal(["2026-11-05", "2026-11-03"], days);
    }

    [Fact]
    public async Task GetReviews_LeavesOutTheDaysBeforeTheWindow()
    {
        await using var rig = new PlannerRig();
        PlannerRig.WriteReviews(rig.App, new ReviewData { Days = [Day(new DateOnly(2026, 10, 1))] });
        using var client = rig.App.CreateClient();

        var body = await client.GetFromJsonAsync<JsonElement>("/api/reviews?days=14");

        Assert.Empty(body.GetProperty("days").EnumerateArray());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("15")]
    public async Task GetReviews_Returns400_OutsideOneToFourteenDays(string days)
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync($"/api/reviews?days={days}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetLatest_ReturnsYesterdaysReview()
    {
        await using var rig = new PlannerRig();
        PlannerRig.WriteReviews(rig.App, new ReviewData { Days = [Day(new DateOnly(2026, 11, 5)), Day(new DateOnly(2026, 11, 4))] });
        using var client = rig.App.CreateClient();

        var review = await client.GetFromJsonAsync<JsonElement>("/api/reviews/latest");

        Assert.Equal("2026-11-05", review.GetProperty("day").GetString());
    }

    [Fact]
    public async Task GetLatest_Returns404_WhenYesterdayIsNotMadeYet()
    {
        await using var rig = new PlannerRig();
        rig.ForgetReviews();
        using var client = rig.App.CreateClient();

        var response = await client.GetAsync("/api/reviews/latest");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Run_MakesTheReviewOfAnAllowedDay()
    {
        await using var rig = new PlannerRig();
        rig.ForgetReviews();
        rig.App.LlmRoutes[FakeLlm.Path] = new FakeRoute(HttpStatusCode.OK, FakeLlm.Completions(NoteReply));
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync("/api/reviews/run?day=2026-11-05", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var review = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("The water heater was ready.", review.GetProperty("aiNote").GetString());
    }

    [Theory]
    [InlineData("2026-11-06")]
    [InlineData("2026-11-07")]
    [InlineData("2026-10-22")]
    [InlineData("not-a-day")]
    [InlineData("")]
    public async Task Run_Refuses_TodayFutureOldAndBadDays(string day)
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var response = await client.PostAsync($"/api/reviews/run?day={day}", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    static DayReview Day(DateOnly day)
    {
        return new DayReview { Day = day, Score = "no problems" };
    }
}
