using Grubbling.Planner;
using Grubbling.Prices;

namespace Grubbling.Agents;

// Publishes "New prices came" when a local day of prices shows up that the last pass did not see. Tomorrow's prices come
// around 13:00, so this is when the agents hear about them. It does not depend on the day plan or on an adjustment, so a home
// with no adjustment hears about new prices too. A singleton: the days seen are kept between passes.
public sealed class NewPricesWatch(AgentEvents events, TimeProvider timeProvider)
{
    // The days of prices seen so far, from today on. A day is kept once seen, so one that is missing for a read is not new again.
    readonly HashSet<DateOnly> seen = [];

    // False until the first pass with prices. That pass only remembers what is there, so a restart does not publish again.
    bool remembered;

    // Called on every minute pass. A null or empty list is no pass at all: the prices are not out yet, or could not be read.
    public void Check(PriceList? prices, TimeZoneInfo zone)
    {
        if (prices is null || prices.Slots.Count == 0)
        {
            return;
        }

        var today = PriceTime.DateOf(timeProvider.GetUtcNow(), zone);
        var days = DaysFrom(prices, zone, today);

        if (!remembered)
        {
            seen.UnionWith(days);
            remembered = true;
            return;
        }

        var appeared = days.Any(day => !seen.Contains(day));
        seen.UnionWith(days);
        seen.RemoveWhere(day => day < today);

        if (appeared)
        {
            events.Publish(GrubblingEventKinds.NewPrices, string.Empty);
        }
    }

    // The local days that have prices, from today on. Yesterday's prices are not new to anyone.
    static List<DateOnly> DaysFrom(PriceList prices, TimeZoneInfo zone, DateOnly today)
    {
        return prices.Slots
            .Select(slot => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(slot.StartUtc, zone).DateTime))
            .Where(day => day >= today)
            .Distinct()
            .ToList();
    }
}
