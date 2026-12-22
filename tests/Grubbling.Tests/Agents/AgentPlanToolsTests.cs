using System.Text.Json;
using Grubbling.Agents;
using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Reviews;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The read tools for the plan, the prices, the reviews and the home's memory.
public sealed class AgentPlanToolsTests
{
    const string Floor = "switch.floor_heat";
    const string Water = "switch.water_heater";

    [Fact]
    public async Task GetPriceCurve_ReturnsPublishedIntervalsForRequestedDay()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(Hours(0.9m), Hours(1.1m));

        var answer = await Run(rig, "get_price_curve", "{\"start_date\":\"2026-11-07\",\"granularity\":\"native\"}", NewAgent());

        Assert.Equal("Europe/Stockholm", answer.GetProperty("homeTimeZone").GetString());
        Assert.Equal("2026-11-07", answer.GetProperty("endDate").GetString());
        var published = answer.GetProperty("published");
        Assert.Equal("available", published.GetProperty("status").GetString());
        var slots = published.GetProperty("slots").EnumerateArray().ToList();
        Assert.Equal(24, slots.Count);
        Assert.All(slots, slot => Assert.Equal(1.1m, slot.GetProperty("price").GetDecimal()));
    }

    [Fact]
    public async Task GetPrices_GivesTodayAndTomorrow_WithTheDayPlansNumbers()
    {
        await using var rig = new PlannerRig();
        await rig.UsePricesAsync(Hours(0.9m), Hours(1.1m));

        var answer = await Run(rig, "get_prices", "{}", NewAgent());

        var days = answer.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal(2, days.Count);
        Assert.Equal("2026-11-06", days[0].GetProperty("date").GetString());
        Assert.Equal("2026-11-07", days[1].GetProperty("date").GetString());
        Assert.Equal(0.9, days[0].GetProperty("median").GetDouble());
        Assert.Equal(1.1, days[1].GetProperty("max").GetDouble());
        Assert.Equal(24, days[0].GetProperty("hours").EnumerateObject().Count());
    }

    [Fact]
    public async Task GetPrices_SaysSoWhenNoPriceSensorIsSet()
    {
        await using var rig = new AgentRig();

        var answer = await Run(rig, "get_prices", "{}", NewAgent());

        Assert.Equal("No price sensor is set.", answer.GetProperty("note").GetString());
        Assert.Empty(answer.GetProperty("days").EnumerateArray());
    }

    [Fact]
    public async Task GetDayPlan_SaysSoBeforeAnyPlan()
    {
        await using var rig = new AgentRig();

        var answer = await Run(rig, "get_day_plan", "{}", NewAgent());

        Assert.Equal("No day plan has been made yet.", answer.GetProperty("note").GetString());
    }

    [Fact]
    public async Task GetDayPlan_ShowsTheOutlookAndTheStepsInScope_InLocalTime()
    {
        await using var rig = new AgentRig();
        rig.SetArea(Floor, "Bathroom");
        rig.SetArea(Water, "Utility");
        await rig.Get<DayPlanStore>().SaveAsync(Plan(
            Step(Floor, 10, 12),
            Step(Water, 2, 3)));
        var agent = NewAgent();
        agent.Scope = new AgentScope { Areas = ["Bathroom"] };

        var answer = await Run(rig, "get_day_plan", "{}", agent);

        Assert.Equal("Expensive at noon.", answer.GetProperty("outlook").GetString());
        var step = Assert.Single(answer.GetProperty("steps").EnumerateArray());
        Assert.Equal(Floor, step.GetProperty("entityId").GetString());
        Assert.Equal("2026-11-06 11:00", step.GetProperty("start").GetString());
        Assert.Equal("2026-11-06 13:00", step.GetProperty("end").GetString());
    }

    [Fact]
    public async Task GetDayPlan_WatchItemsOutsideTheScopeAreLeftOut()
    {
        await using var rig = new AgentRig();
        var plan = Plan();
        plan = plan with
        {
            Watch =
            [
                new DayPlanWatch(Floor, Below: 18, Above: null, Reason: "Floor cools"),
                new DayPlanWatch(Water, Below: null, Above: 60, Reason: "Tank hot")
            ]
        };
        await rig.Get<DayPlanStore>().SaveAsync(plan);
        var agent = AgentRig.WholeHomeAgent("get_day_plan");
        agent.Scope = new AgentScope { EntityIds = [Floor] };

        var answer = await Run(rig, "get_day_plan", "{}", agent);

        var watch = Assert.Single(answer.GetProperty("watch").EnumerateArray());
        Assert.Equal("Floor cools", watch.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task GetReviews_ReturnsTheNewestDays_WithTheirScoreAndNote()
    {
        await using var rig = new AgentRig();
        var reviews = rig.Get<DayReviewStore>();
        var today = new DateOnly(2026, 11, 6);
        await reviews.SaveDayAsync(Review(new DateOnly(2026, 11, 4), "2 of 3 goals met.", "Cold night."), today);
        await reviews.SaveDayAsync(Review(new DateOnly(2026, 11, 5), "3 of 3 goals met.", "A calm day."), today);

        var answer = await Run(rig, "get_reviews", "{\"days\":1}", NewAgent());

        var review = Assert.Single(answer.GetProperty("reviews").EnumerateArray());
        Assert.Equal("2026-11-05", review.GetProperty("day").GetString());
        Assert.Equal("3 of 3 goals met.", review.GetProperty("score").GetString());
        Assert.Equal("A calm day.", review.GetProperty("note").GetString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"days\":0}")]
    [InlineData("{\"days\":8}")]
    public async Task GetReviews_GivesErrorTextForBadDays(string arguments)
    {
        await using var rig = new AgentRig();

        var answer = await Run(rig, "get_reviews", arguments, NewAgent());

        Assert.Equal("days must be a number from 1 to 7.", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task GetMemory_GivesTheNotesAndTheProfilesInScope()
    {
        await using var rig = new AgentRig();
        rig.SetArea(Floor, "Bathroom");
        rig.SetArea(Water, "Utility");
        var home = rig.Get<HomeStore>();
        await home.AddNoteAsync("The bathroom floor takes two hours to warm up.", null);
        await home.AddNoteAsync("The water heater is noisy.", Water);
        await home.SaveProfileAsync(new DeviceProfile { EntityId = Floor, CanShift = true, Room = "Bathroom" });
        await home.SaveProfileAsync(new DeviceProfile { EntityId = Water, CanShift = true });
        var agent = NewAgent();
        agent.Scope = new AgentScope { Areas = ["Bathroom"] };

        var answer = await Run(rig, "get_memory", "{}", agent);

        var note = Assert.Single(answer.GetProperty("notes").EnumerateArray());
        Assert.Equal("The bathroom floor takes two hours to warm up.", note.GetProperty("text").GetString());
        var device = Assert.Single(answer.GetProperty("devices").EnumerateArray());
        Assert.Equal(Floor, device.GetProperty("entityId").GetString());
    }

    static Agent NewAgent()
    {
        return AgentRig.WholeHomeAgent("get_prices");
    }

    static decimal[] Hours(decimal price)
    {
        return Enumerable.Repeat(price, 24).ToArray();
    }

    // Two steps, one for each device, both on 2026-11-06 in the home's zone.
    static DayPlan Plan(params DayPlanStep[] steps)
    {
        return new DayPlan(
            Day: new DateOnly(2026, 11, 6),
            MadeAtUtc: AgentRig.MorningUtc,
            Trigger: "First plan",
            Outlook: "Expensive at noon.",
            Steps: steps.ToList(),
            Struck: [],
            Watch: [],
            FromAi: true,
            ModelName: null,
            PriceFingerprint: "prices",
            AdjustmentsKey: "abc12345:1");
    }

    // A step from the given hour to the next, on the morning of the rig's day. Hours are UTC, so local is one hour later.
    static DayPlanStep Step(string entityId, int startUtcHour, int endUtcHour)
    {
        var day = new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);
        return new DayPlanStep("abc12345", entityId, day.AddHours(startUtcHour), day.AddHours(endUtcHour), 20, "Cheap hours.");
    }

    static DayReview Review(DateOnly day, string score, string note)
    {
        return new DayReview
        {
            Day = day,
            Score = score,
            AiNote = note,
            CreatedUtc = AgentRig.MorningUtc
        };
    }

    static async Task<JsonElement> Run(AgentRig rig, string tool, string argumentsJson, Agent agent)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var context = rig.Context(agent);
        var answer = await rig.Tool(tool).RunAsync(arguments.RootElement.Clone(), context, CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }

    static async Task<JsonElement> Run(PlannerRig rig, string tool, string argumentsJson, Agent agent)
    {
        using var arguments = JsonDocument.Parse(argumentsJson);
        var context = new AgentToolContext(agent, AgentRig.Zone, "run0001", false, new Dictionary<string, string>());
        var tools = rig.Get<AgentToolbox>();
        var answer = await tools.Find(tool)!.RunAsync(arguments.RootElement.Clone(), context, CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
