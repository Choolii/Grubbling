using System.Globalization;
using Grubbling.Planner;

namespace Grubbling.Tests.Simulation;

// The prices a Nordpool sensor would report in one scenario, in 15-minute slots. Each day's prices come out at a set
// time on the day before, as Nordpool publishes them. A scenario can move that time, or never publish one day.
// The prices follow a daily curve, so the right answer is known: 02:00 to 05:00 is cheap, and 07:00 to 09:00 and
// 17:00 to 20:00 are the peaks.
public sealed class PriceScenario
{
    public const string SensorId = "sensor.nordpool";

    static readonly TimeSpan SlotLength = TimeSpan.FromMinutes(15);

    readonly decimal[] hourly;
    readonly TimeOnly publishAt;
    readonly DateOnly? missingDay;

    // A change that takes effect at changeAt. The hours it changes take changedHourly from then on, and the sensor lists
    // them at their old price until then. Without a change, changedHourly is the same as hourly.
    readonly DateTimeOffset? changeAt;
    readonly decimal[] changedHourly;

    PriceScenario(string name, decimal[] hourly, TimeOnly publishAt, DateOnly? missingDay, DateTimeOffset? changeAt = null, decimal[]? changedHourly = null)
    {
        Name = name;
        this.hourly = hourly;
        this.publishAt = publishAt;
        this.missingDay = missingDay;
        this.changeAt = changeAt;
        this.changedHourly = changedHourly ?? hourly;
    }

    public string Name { get; }

    // Tomorrow's prices come out at 13:15, as they do in the real market.
    public static PriceScenario Normal()
    {
        return new PriceScenario("Normal", DailyCurve(), new TimeOnly(13, 15), null);
    }

    // Tomorrow's prices come out late, at 20:00.
    public static PriceScenario TomorrowLate()
    {
        return new PriceScenario("TomorrowLate", DailyCurve(), new TimeOnly(20, 0), null);
    }

    // One day's prices never come out, so the deadline of that day has to be met on the fallback.
    public static PriceScenario TomorrowMissing(DateOnly day)
    {
        return new PriceScenario("TomorrowMissing", DailyCurve(), new TimeOnly(13, 15), day);
    }

    // The same price all day, so the cheapest hours are simply the first ones.
    public static PriceScenario Flat()
    {
        return new PriceScenario("Flat", Repeat(0.50m), new TimeOnly(13, 15), null);
    }

    // Prices go below zero around noon, from 11:00 to 14:00.
    public static PriceScenario Negative()
    {
        var hourly = WithHours(DailyCurve(), (11, -0.10m), (12, -0.10m), (13, -0.10m));
        return new PriceScenario("Negative", hourly, new TimeOnly(13, 15), null);
    }

    // One very expensive hour inside the cheap night, from 03:00 to 04:00.
    public static PriceScenario Spike()
    {
        var hourly = WithHours(DailyCurve(), (3, 9.00m));
        return new PriceScenario("Spike", hourly, new TimeOnly(13, 15), null);
    }

    // The same prices, except that the given hours change at this moment. The sensor lists the old prices until then, as
    // it lists a revision only once the revision is out.
    public PriceScenario ChangedAt(DateTimeOffset at, params (int Hour, decimal Price)[] changes)
    {
        var changed = WithHours((decimal[])hourly.Clone(), changes);
        return new PriceScenario($"{Name}, prices change at {SimulationClock.ClockText(at)}", hourly, publishAt, missingDay, at, changed);
    }

    // The price of the hour that starts at this moment, as it finally is, in SEK/kWh. The cost checks use these.
    public decimal PriceAt(DateTimeOffset utc)
    {
        return changedHourly[SimulationClock.ToLocal(utc).Hour];
    }

    // The price the sensor lists for the hour that starts at slotStart, as it reads at asAt.
    decimal ListedPrice(DateTimeOffset slotStart, DateTimeOffset asAt)
    {
        var hour = SimulationClock.ToLocal(slotStart).Hour;
        return changeAt is { } at && asAt >= at ? changedHourly[hour] : hourly[hour];
    }

    // The 15-minute slots that cover [fromUtc, toUtc), with their real prices. Whether they were published is not asked here.
    public List<PriceSlot> Slots(DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        var slots = new List<PriceSlot>();
        for (var start = Floor(fromUtc); start < toUtc; start += SlotLength)
        {
            slots.Add(new PriceSlot(start, start + SlotLength, PriceAt(start)));
        }

        return slots;
    }

    // When one day's prices come out. Null when they never do.
    public DateTimeOffset? PublishedAt(DateOnly day)
    {
        if (day == missingDay)
        {
            return null;
        }

        return SimulationClock.At(day.AddDays(-1), publishAt);
    }

    // The latest publication among the days that a span touches. Null when one of those days never comes out, because
    // then the planner cannot know the whole span.
    public DateTimeOffset? KnownBy(DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        DateTimeOffset? latest = null;
        var lastDay = SimulationClock.DateOf(toUtc.AddTicks(-1));

        for (var day = SimulationClock.DateOf(fromUtc); day <= lastDay; day = day.AddDays(1))
        {
            var published = PublishedAt(day);
            if (published is null)
            {
                return null;
            }

            if (latest is null || published > latest)
            {
                latest = published;
            }
        }

        return latest;
    }

    // The sensor as Home Assistant shows it at this moment: today's prices, and tomorrow's once they are out.
    public object SensorState(DateTimeOffset nowUtc)
    {
        var today = SimulationClock.DateOf(nowUtc);
        return new
        {
            entity_id = SensorId,
            state = ListedPrice(nowUtc, nowUtc).ToString("0.00", CultureInfo.InvariantCulture),
            attributes = new
            {
                friendly_name = "Nordpool",
                unit_of_measurement = "SEK/kWh",
                raw_today = Listed(today, nowUtc),
                raw_tomorrow = Listed(today.AddDays(1), nowUtc)
            }
        };
    }

    // One day's prices as the sensor lists them, or nothing before they are out.
    List<object> Listed(DateOnly day, DateTimeOffset nowUtc)
    {
        var published = PublishedAt(day);
        if (published is null || nowUtc < published)
        {
            return [];
        }

        return Slots(SimulationClock.Midnight(day), SimulationClock.Midnight(day.AddDays(1)))
            .Select(slot => (object)new { start = slot.StartUtc, end = slot.EndUtc, value = ListedPrice(slot.StartUtc, nowUtc) })
            .ToList();
    }

    // Slots start on the quarter hour. A span that starts between two of them is covered from the slot before.
    static DateTimeOffset Floor(DateTimeOffset time)
    {
        var ticks = time.UtcTicks - time.UtcTicks % SlotLength.Ticks;
        return new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    // SEK/kWh for each local hour, 0 to 23. Cheap from 02 to 05, peaks from 07 to 09 and 17 to 20.
    static decimal[] DailyCurve()
    {
        return
        [
            0.60m, 0.60m, 0.20m, 0.20m, 0.20m, 0.50m, 0.80m, 1.80m,
            1.80m, 0.90m, 0.90m, 0.90m, 0.90m, 0.90m, 0.90m, 0.90m,
            0.90m, 1.60m, 1.60m, 1.60m, 0.70m, 0.70m, 0.70m, 0.70m
        ];
    }

    static decimal[] Repeat(decimal price)
    {
        return Enumerable.Repeat(price, 24).ToArray();
    }

    static decimal[] WithHours(decimal[] curve, params (int Hour, decimal Price)[] changes)
    {
        foreach (var (hour, price) in changes)
        {
            curve[hour] = price;
        }

        return curve;
    }
}
