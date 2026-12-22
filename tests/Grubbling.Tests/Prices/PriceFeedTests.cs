using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Tests.Fakes;
using Xunit;
using static Grubbling.Tests.Fakes.PriceFixtures;

namespace Grubbling.Tests.Prices;

// The feed: how the service answers are asked for, cached, and reported when they fail.
public sealed class PriceFeedTests
{
    static readonly DateTimeOffset NowUtc = PlannerRig.NowUtc;

    [Fact]
    public async Task TomorrowsFailure_IsAskedOnceEveryTenMinutes_NotEveryPass()
    {
        // Tomorrow's prices are not out until the afternoon, so the service refuses. The refusal is kept for ten minutes.
        var fake = new NordPoolFake();
        fake.FailingDates.Add("2026-11-07");
        var time = new ManualTimeProvider(NowUtc);
        await using var app = CreateApp(fake, time);
        var feed = app.Services.GetRequiredService<PriceFeed>();
        var recipe = ParseRecipe(LearnReplies.NordPoolService);

        var first = await feed.ReadAsync(recipe, NordPoolFake.Sensor, Friday);
        await feed.ReadAsync(recipe, NordPoolFake.Sensor, Friday);
        Assert.Equal(1, fake.ServiceCalls["2026-11-07"]);
        Assert.False(first.ReadFailed);

        time.Now = NowUtc.AddMinutes(11);
        await feed.ReadAsync(recipe, NordPoolFake.Sensor, Friday);
        Assert.Equal(2, fake.ServiceCalls["2026-11-07"]);
    }

    [Fact]
    public async Task TodaysFailure_MarksTheReadAsFailed()
    {
        var fake = new NordPoolFake();
        fake.FailingDates.Add("2026-11-06");
        await using var app = CreateApp(fake, new ManualTimeProvider(NowUtc));
        var feed = app.Services.GetRequiredService<PriceFeed>();

        var inputs = await feed.ReadAsync(ParseRecipe(LearnReplies.NordPoolService), NordPoolFake.Sensor, Friday);

        Assert.True(inputs.ReadFailed);
    }

    [Fact]
    public async Task TemplateFailure_DoesNotEscapePriceSource_ItIsReportedAsAFailedRead()
    {
        var fake = new NordPoolFake { TemplateFails = true };
        await using var app = CreateApp(fake, new ManualTimeProvider(NowUtc));
        await app.Services.GetRequiredService<HomeStore>()
            .SetPriceSensorAsync(NordPoolFake.Sensor, ParseRecipe(LearnReplies.NordPoolService));

        var prices = await app.Services.GetRequiredService<PriceSource>().ReadAsync();

        Assert.NotNull(prices);
        Assert.True(prices.ReadFailed);
        Assert.Empty(prices.Slots);
    }

    static GrubblingAppFactory CreateApp(NordPoolFake fake, ManualTimeProvider time)
    {
        return new GrubblingAppFactory(HttpStatusCode.OK, "[]", null)
        {
            HomeAnswer = fake.Answer,
            Time = time
        };
    }

    static PriceRecipe ParseRecipe(string json)
    {
        return JsonSerializer.Deserialize<PriceRecipe>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("The test recipe is empty.");
    }
}
