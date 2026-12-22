using System.Text.Json.Serialization;
using Grubbling.DayPlans;

namespace Grubbling.Outlook;

// What the AI reads to look at the coming days: the published prices, the forecast after them, the devices Grubbling
// adjusts, in the user's words, and the look it made before this one. Built by code and sent as JSON.
public sealed record DaysAheadInput(
    string Now,
    List<DayPrices> Prices,
    ForecastInput Forecast,
    List<DaysAheadDevice> Adjustments,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DaysAheadLook? Earlier = null);

// An adjusted device and what the user wants of it, in the user's words. Quota is set for a switch that may wait for cheap
// hours as long as it gets its amount in each period, so the look can say which days suit it (see QuotaFacts).
public sealed record DaysAheadDevice(
    string EntityId,
    string Intent,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] QuotaFacts? Quota = null);

// A look the AI made, as the AI reads it: the next look reads the one before it, and the day plan the newest. Made is local
// "yyyy-MM-dd HH:mm".
public sealed record DaysAheadLook(string Made, string Summary, List<DayAheadInput> Days);

// One day as the AI reads and writes it. Date is "yyyy-MM-dd".
public sealed record DayAheadInput(string Date, string Kind, string Note, bool Sure);
