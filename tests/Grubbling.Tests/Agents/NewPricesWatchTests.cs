using Grubbling.Agents;
using Grubbling.Planner;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// "New prices came": published once when a local day of prices shows up that the last pass did not see. It is not tied to a
// day plan, so a home with no adjustment hears about new prices too.
public sealed class NewPricesWatchTests
{
    // 2026-11-06 13:00 in Stockholm, when tomorrow's prices have come.
    static readonly DateTimeOffset AfternoonUtc = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheFirstPassAfterAStart_PublishesNothing_EvenWithTomorrowsPrices()
    {
        var events = new AgentEvents();
        var watch = new NewPricesWatch(events, new ManualTimeProvider(AfternoonUtc));

        watch.Check(TodayAndTomorrow(), AgentRig.Zone);

        Assert.Empty(events.Take());
    }

    [Fact]
    public void TomorrowsPricesAppearing_PublishOnce()
    {
        var events = new AgentEvents();
        var watch = new NewPricesWatch(events, new ManualTimeProvider(AfternoonUtc));
        watch.Check(TodayOnly(), AgentRig.Zone);

        watch.Check(TodayAndTomorrow(), AgentRig.Zone);

        var published = Assert.Single(events.Take());
        Assert.Equal(GrubblingEventKinds.NewPrices, published.Kind);
    }

    [Fact]
    public void TheSamePricesAgain_PublishNothing()
    {
        var events = new AgentEvents();
        var watch = new NewPricesWatch(events, new ManualTimeProvider(AfternoonUtc));
        watch.Check(TodayOnly(), AgentRig.Zone);
        watch.Check(TodayAndTomorrow(), AgentRig.Zone);
        events.Take();

        watch.Check(TodayAndTomorrow(), AgentRig.Zone);
        watch.Check(TodayAndTomorrow(), AgentRig.Zone);

        Assert.Empty(events.Take());
    }

    // A day that drops out of the list for one read is not new when it comes back, so it is not published twice.
    [Fact]
    public void ADayThatComesBackAfterAMissingRead_IsNotPublishedAgain()
    {
        var events = new AgentEvents();
        var watch = new NewPricesWatch(events, new ManualTimeProvider(AfternoonUtc));
        watch.Check(TodayOnly(), AgentRig.Zone);
        watch.Check(TodayAndTomorrow(), AgentRig.Zone);
        events.Take();

        watch.Check(TodayOnly(), AgentRig.Zone);
        watch.Check(TodayAndTomorrow(), AgentRig.Zone);

        Assert.Empty(events.Take());
    }

    // No prices means no pass: the sensor is not set, or its prices are not read yet. That does not count as the first pass.
    [Fact]
    public void NoPrices_DoNotCountAsTheFirstPass()
    {
        var events = new AgentEvents();
        var watch = new NewPricesWatch(events, new ManualTimeProvider(AfternoonUtc));
        watch.Check(null, AgentRig.Zone);
        watch.Check(new PriceList([], "SEK/kWh"), AgentRig.Zone);
        watch.Check(TodayOnly(), AgentRig.Zone);

        watch.Check(TodayAndTomorrow(), AgentRig.Zone);

        Assert.Single(events.Take());
    }

    // The agents hear about it through the minute pass, even with no adjustment in the home and no day plan made.
    [Fact]
    public async Task WithNoAdjustment_AnAgentWaitingForNewPrices_IsQueuedOnceTomorrowsPricesCome()
    {
        await using var rig = new AgentRig(AfternoonUtc);
        var agent = AgentRig.WholeHomeAgent();
        agent.Events = [new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = GrubblingEventKinds.NewPrices }];
        await rig.SaveAgentAsync(agent);
        var scheduler = rig.Get<AgentScheduler>();

        await scheduler.RunDueAsync(AgentRig.Zone, TodayOnly(), CancellationToken.None);
        Assert.Equal(0, rig.Get<AgentQueue>().Waiting);

        await scheduler.RunDueAsync(AgentRig.Zone, TodayAndTomorrow(), CancellationToken.None);
        await scheduler.RunDueAsync(AgentRig.Zone, TodayAndTomorrow(), CancellationToken.None);

        Assert.Equal(1, rig.Get<AgentQueue>().Waiting);
        var item = await rig.Get<AgentQueue>().NextAsync(CancellationToken.None);
        Assert.Equal("Event: Grubbling — New prices came", item.Trigger);
    }

    // Friday's prices only, from midnight on the Friday in Stockholm.
    static PriceList TodayOnly()
    {
        return Prices(days: 1);
    }

    // Friday and Saturday, which is what the home has once tomorrow's prices are out.
    static PriceList TodayAndTomorrow()
    {
        return Prices(days: 2);
    }

    static PriceList Prices(int days)
    {
        var slots = PriceFixtures.HourlySlots(PriceFixtures.FridayStartUtc, Enumerable.Repeat(0.5m, 24 * days), 60);
        return new PriceList(slots, "SEK/kWh");
    }
}
