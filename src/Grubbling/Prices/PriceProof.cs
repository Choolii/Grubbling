using System.Globalization;
using Grubbling.HomeAssistant;
using Grubbling.Planner;

namespace Grubbling.Prices;

// The proof: the checks a recipe must pass before anyone relies on it. First its shape, then its prices. The learner and
// the save from Settings both come through ProveAsync, so a recipe is checked the same way however it arrives.
// Each check names the first problem in plain words, without a full stop, because the AI reads the words back on its retry.
public sealed class PriceProof(PriceFeed feed, TimeProvider timeProvider)
{
    // Prices can be negative, and a sensor may show ore, cents or pence, which are hundreds of times the price in SEK.
    // So the range is loose. It only catches nonsense. The real work is done by the price-now match and by the
    // 1000-times hint, which compare the prices with the sensor itself.
    const decimal MinPrice = -1000m;
    const decimal MaxPrice = 10000m;

    // A day has 24 hours. At least 20 of them must be covered, so a list with a few missing hours still passes, while
    // a list with half the day missing, or another day's prices, does not.
    const double MinHoursToday = 20;

    public async Task<ProofOutcome> ProveAsync(PriceRecipe recipe, string sensorId, SensorServices services, TimeZoneInfo zone, CancellationToken ct = default)
    {
        var shapeProblem = FindShapeProblem(recipe, services);
        if (shapeProblem is not null)
        {
            return ProofOutcome.Refused(shapeProblem);
        }

        var nowUtc = timeProvider.GetUtcNow();
        var today = PriceTime.DateOf(nowUtc, zone);
        var inputs = await feed.ReadAsync(recipe, sensorId, today, ct);
        var prices = PriceRecipeReader.Read(recipe, inputs, zone, today);

        var priceProblem = FindProblem(prices, inputs.Sensor, zone, nowUtc, today);
        if (priceProblem is not null)
        {
            return ProofOutcome.Refused(priceProblem);
        }

        return ProofOutcome.Passed(PricePreview.Of(prices, inputs.Sensor, nowUtc, recipe.Description));
    }

    // ---- Shape checks: the recipe has what its shape needs, and a service it calls is one the integration offers.

    // Null when the recipe has what its shape needs. Otherwise the first thing that is missing or wrong.
    internal static string? FindShapeProblem(PriceRecipe recipe, SensorServices services)
    {
        if (string.IsNullOrWhiteSpace(recipe.Description))
        {
            return "description needs one plain sentence";
        }

        if (recipe.Factor <= 0)
        {
            return "factor must be above 0";
        }

        return recipe.Shape switch
        {
            PriceShapes.ObjectList => ObjectListProblem(recipe.ObjectList),
            PriceShapes.KeyedByHour => KeyedByHourProblem(recipe.KeyedByHour),
            PriceShapes.ServiceResponse => ServiceResponseProblem(recipe.ServiceResponse, services),
            _ => "shape must be objectList, keyedByHour or serviceResponse"
        };
    }

    static string? ObjectListProblem(ObjectListShape? shape)
    {
        if (shape?.Lists is null || shape.Lists.Count == 0)
        {
            return "objectList needs at least one list";
        }

        foreach (var part in shape.Lists)
        {
            if (string.IsNullOrWhiteSpace(part.Attribute))
            {
                return "every list needs an attribute name";
            }

            var problem = FieldsProblem(part.Fields);
            if (problem is not null)
            {
                return problem;
            }
        }

        return null;
    }

    static string? KeyedByHourProblem(KeyedByHourShape? shape)
    {
        if (shape is null || !HasHour(shape.TodayPattern))
        {
            return "keyedByHour needs a todayPattern with {HH} in it";
        }

        if (!string.IsNullOrWhiteSpace(shape.TomorrowPattern) && !HasHour(shape.TomorrowPattern))
        {
            return "tomorrowPattern must contain {HH}";
        }

        return null;
    }

    // Only a service the integration lists as answering with a response can be called, with data that service describes.
    static string? ServiceResponseProblem(ServiceResponseShape? shape, SensorServices services)
    {
        if (shape is null || string.IsNullOrWhiteSpace(shape.Domain) || string.IsNullOrWhiteSpace(shape.Service))
        {
            return "serviceResponse needs a domain and a service";
        }

        if (!services.Allows(shape.Domain, shape.Service))
        {
            return $"{shape.Domain}.{shape.Service} is not a service of this sensor's integration that answers with a response";
        }

        var keys = shape.Data?.Keys ?? Enumerable.Empty<string>();
        if (!services.AcceptsData(shape.Domain, shape.Service, keys))
        {
            return $"the data for {shape.Domain}.{shape.Service} has a key that is not one of its fields";
        }

        if (shape.Path is null)
        {
            return "path must be a list of names, empty when the answer is the list";
        }

        return FieldsProblem(shape.Fields);
    }

    static string? FieldsProblem(SlotFields? fields)
    {
        if (fields is null)
        {
            return "fields are missing";
        }

        if (string.IsNullOrWhiteSpace(fields.StartField))
        {
            return "fields need a startField";
        }

        if (string.IsNullOrWhiteSpace(fields.PriceField))
        {
            return "fields need a priceField";
        }

        if (!fields.HasEndField && fields.SlotMinutes <= 0)
        {
            return "fields need an endField, or a slotMinutes above 0";
        }

        return null;
    }

    static bool HasHour(string? pattern)
    {
        return pattern is not null && pattern.Contains("{HH}", StringComparison.Ordinal);
    }

    // ---- Price checks: the prices read with the recipe are a day, in order, in a sane range, and agree with the sensor.

    // Null when the prices pass. Otherwise the first problem found.
    public static string? FindProblem(PriceList prices, EntityState? sensor, TimeZoneInfo zone, DateTimeOffset nowUtc, DateOnly today)
    {
        var hours = SlotsOnDay(prices.Slots, zone, today).Sum(slot => (slot.EndUtc - slot.StartUtc).TotalHours);
        if (hours < MinHoursToday)
        {
            return $"it gives {(int)hours} hours of prices for today, and at least {MinHoursToday} are needed";
        }

        var overlap = FindOverlap(prices.Slots);
        if (overlap is not null)
        {
            return overlap;
        }

        foreach (var slot in prices.Slots)
        {
            if (slot.Price < MinPrice || slot.Price > MaxPrice)
            {
                return $"one price is {Text(slot.Price)}, outside {Text(MinPrice)} to {Text(MaxPrice)} per kWh, so the Factor may be wrong";
            }
        }

        return FindNowProblem(prices.Slots, sensor, nowUtc);
    }

    // The sorted slots must not overlap. A price that covers the same time twice would be read twice.
    static string? FindOverlap(List<PriceSlot> slots)
    {
        for (var i = 1; i < slots.Count; i++)
        {
            if (slots[i].StartUtc < slots[i - 1].EndUtc)
            {
                return "two prices cover the same time";
            }
        }

        return null;
    }

    // The price now must match the sensor's number, when the sensor has one. A sensor that says "unavailable" is not compared.
    static string? FindNowProblem(List<PriceSlot> slots, EntityState? sensor, DateTimeOffset nowUtc)
    {
        var state = StateNumber(sensor);
        if (sensor is null || state is null)
        {
            return null;
        }

        var now = SlotAt(slots, nowUtc);
        if (now is null)
        {
            return "there is no price for the current time, but the sensor has a number";
        }

        if (MatchesSensor(sensor, slots, nowUtc) == true)
        {
            return null;
        }

        if (AboutThousandTimes(state.Value, now.Price))
        {
            return $"the sensor says {sensor.State} but the price is {Text(now.Price)}, about 1000 times as much, so the Factor is probably wrong. Prices per MWh need a Factor of 0.001";
        }

        return $"the sensor says {sensor.State} but the price for the current time is {Text(now.Price)}";
    }

    // Whether the prices agree with the sensor's number. Null when there is nothing to compare.
    //
    // Some sensors update their number only now and then. Nord Pool with 15-minute prices was seen showing the price from
    // 06:00 at 06:38. So the number may also match the price at the moment the sensor last changed. That still proves the
    // recipe reads the right prices at the right times.
    public static bool? MatchesSensor(EntityState? sensor, List<PriceSlot> slots, DateTimeOffset nowUtc)
    {
        var state = StateNumber(sensor);
        var now = SlotAt(slots, nowUtc);
        if (sensor is null || state is null || now is null)
        {
            return null;
        }

        if (Matches(sensor.State, state.Value, now.Price))
        {
            return true;
        }

        var whenChanged = SlotAt(slots, sensor.LastChanged);
        return whenChanged is not null && Matches(sensor.State, state.Value, whenChanged.Price);
    }

    // True when the price and the sensor agree within the sensor's rounding. The sensor shows its state with a fixed number
    // of decimals, so the price may differ by half of the last one shown. On a large state, one percent is the wider
    // allowance. A state of 0.9 therefore matches 0.94 but not 0.96, and 239 matches 239.4 but not 241.
    public static bool Matches(string stateText, decimal state, decimal price)
    {
        var halfLastDecimal = 0.5m;
        for (var i = 0; i < ShownDecimals(stateText); i++)
        {
            halfLastDecimal /= 10m;
        }

        var tolerance = Math.Max(halfLastDecimal, 0.01m * Math.Abs(state));
        return Math.Abs(state - price) <= tolerance;
    }

    // The number of decimals the sensor shows, such as 2 for "0.90". Zero when it shows none.
    static int ShownDecimals(string text)
    {
        var point = text.IndexOf('.', StringComparison.Ordinal);
        return point < 0 ? 0 : text.Length - point - 1;
    }

    // The sensor's state as a number, or null when it is not one, such as "unavailable".
    public static decimal? StateNumber(EntityState? sensor)
    {
        if (sensor is null)
        {
            return null;
        }

        return decimal.TryParse(sensor.State, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    // The slot that holds this moment, or null when no slot does.
    public static PriceSlot? SlotAt(IEnumerable<PriceSlot> slots, DateTimeOffset utc)
    {
        return slots.FirstOrDefault(slot => slot.StartUtc <= utc && utc < slot.EndUtc);
    }

    // The slots that start on this local day, in the home's zone.
    public static List<PriceSlot> SlotsOnDay(IEnumerable<PriceSlot> slots, TimeZoneInfo zone, DateOnly day)
    {
        return slots.Where(slot => PriceTime.DateOf(slot.StartUtc, zone) == day).ToList();
    }

    // Prices per MWh are a thousand times prices per kWh. A ratio near that is a Factor mistake, not a price.
    static bool AboutThousandTimes(decimal state, decimal price)
    {
        if (state == 0m || price == 0m)
        {
            return false;
        }

        var ratio = Math.Abs(price / state);
        if (ratio < 1m)
        {
            ratio = 1m / ratio;
        }

        return ratio is >= 900m and <= 1100m;
    }

    static string Text(decimal value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}

// The result of a proof. Preview is set when the recipe passed. Otherwise Problem says why it did not.
public sealed record ProofOutcome(string Problem, PricePreview? Preview)
{
    public static ProofOutcome Refused(string problem)
    {
        return new ProofOutcome(problem, null);
    }

    public static ProofOutcome Passed(PricePreview preview)
    {
        return new ProofOutcome(string.Empty, preview);
    }
}
