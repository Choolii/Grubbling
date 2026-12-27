using System.Text.Json.Serialization;
using Grubbling.Outlook;

namespace Grubbling.DayPlans;

// What the AI reads to plan the day: the prices, the adjustments that run, the outdoor temperature and the recent reviews.
// Built by code and sent as JSON. It is kept short, because a cheap model reads it several times a day.
// Event is what happened since the last plan, such as a watched temperature crossing its limit. It is left out when nothing did.
// Forecast is the guess for the days after the published prices. It is left out when the user has none turned on.
// OutdoorForecast is the hourly outdoor temperature ahead, Buildings what an agent learned about how each building holds its
// heat, and HomeNotes the home's memory. EarlierPlan is the plan before this one: its outlook and the steps it still had
// ahead (see DayPlanEarlier). DaysAhead is the AI's newest look at the coming days (see Outlook). Solar is the sun
// that is left to use. Each is left out when there is none.
public sealed record DayPlanInput(
    string Now,
    List<DayPrices> Prices,
    List<AdjustmentFacts> Adjustments,
    List<SensorReading> Outdoor,
    string RecentReviews,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Event = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ForecastInput? Forecast = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OutdoorForecastInput? OutdoorForecast = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<BuildingInput>? Buildings = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<HomeNoteInput>? HomeNotes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EarlierPlanInput? EarlierPlan = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DaysAheadLook? DaysAhead = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SolarInput? Solar = null);

// The sun that is left for the adjustments (see DayPlanSolar). Hours is kWh, keyed "HH" in the home's zone, and hours with
// none are left out. SellPrice is what sold electricity pays, in the prices' unit, which is what using it costs.
public sealed record SolarInput(decimal SellPrice, List<SolarDay> Days);

public sealed record SolarDay(DateOnly Date, Dictionary<string, decimal> Hours);

// The price forecast: its source and unit, its own average for today, and one line per later day. Low and High are the
// average of the forecast's likely range. CheapestHour and DearestHour are "HH" in local time.
public sealed record ForecastInput(string Source, string? Unit, decimal TodayAverage, List<ForecastDay> Days);

public sealed record ForecastDay(DateOnly Date, decimal Average, decimal Low, decimal High, string CheapestHour, string DearestHour);

// One local day's prices. Hours holds the average of each hour's 15-minute slots, keyed "HH" in the home's zone.
public sealed record DayPrices(
    DateOnly Date,
    string? Unit,
    decimal Min,
    decimal Max,
    decimal Median,
    Dictionary<string, decimal> Hours);

// One active adjustment, with its device and guard as they are now. Null numbers mean the home does not report them.
// Lessons is what earlier daily reviews taught about it (see AdjustmentLessonStore). Empty when nothing is learned yet.
// ReadyBy and ReadyAtLeast are the times the device must be ready by (see ReadyByRule). Kind is the device's domain,
// such as climate or water_heater, so the AI knows what it is planning. Runs is set for a device that is switched on for
// runs (see AdjustmentRuns), and left out otherwise. OnWhenExpensive is true for a switch that is on in the stretches the
// plan calls expensive (see Adjustment.OnWhenExpensive), and left out otherwise. Raise is set when the setting may only
// go up slowly, and left out otherwise. Quota is set for a switch that may wait for cheap hours as long as it gets its
// amount in each period (see AdjustmentQuota), and left out otherwise. PowerKw is what the device draws, when the user has
// said it.
public sealed record AdjustmentFacts(
    string InstructionId,
    string EntityId,
    string Name,
    string Intent,
    string Text,
    decimal MinValue,
    decimal MaxValue,
    decimal? NormalValue,
    decimal? CurrentSetting,
    decimal? CurrentTemperature,
    decimal? GuardBelow,
    List<SensorReading> GuardSensors,
    List<string> Lessons,
    List<string> ReadyBy,
    decimal? ReadyAtLeast,
    string Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RunFacts? Runs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? OnWhenExpensive = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RaiseFacts? Raise = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? GuardAbove = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] QuotaFacts? Quota = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<string>? Handbook = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PowerKw = null);

// How fast the setting may go up (see AdjustmentRaise): at most Step at a time, then not again for EveryMinutes.
public sealed record RaiseFacts(decimal Step, int EveryMinutes);

// A quota as the AI reads it (see AdjustmentQuota). Done and Left are in Unit, and HoursNeeded is how long the switch must
// still be on. HoursLeft is how long the period still runs. PeriodEnd is local "yyyy-MM-dd HH:mm". PerHour is how much one
// hour on gives, in Unit, so the AI can tell how many hours the rest needs.
public sealed record QuotaFacts(
    decimal Amount,
    string Unit,
    int EveryDays,
    string PeriodEnd,
    decimal Done,
    decimal Left,
    decimal HoursNeeded,
    decimal HoursLeft,
    decimal PerHour);

// The limits of a device that runs in turns, and whether it is on now. CheapMaxMinutes is null when a cheap stretch
// allows no longer run. RestMinutes is the pause code keeps between two runs. Temperature is the average of the guard
// sensors that have a reading, the one number code compares with the floor and the ceiling; null when none has.
// StartedByCode is when, in the last day, code had to start a run because no planned one kept the place warm, local
// "yyyy-MM-dd HH:mm". Left out when it never had to.
public sealed record RunFacts(
    string OnMode,
    int MaxMinutes,
    int? CheapMaxMinutes,
    int RestMinutes,
    bool IsOn,
    decimal? Temperature = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<string>? StartedByCode = null);

// A temperature sensor and its reading now. Value is null when the sensor has no number at the moment. Updated is when it
// last reported, local "yyyy-MM-dd HH:mm", null when not known. Stale is true when that is long ago, such as a sensor with
// a flat battery that still shows its last number; it is left out of the JSON when false.
public sealed record SensorReading(
    string EntityId,
    string Name,
    decimal? Value,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Updated = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Stale = false);
