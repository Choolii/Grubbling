using System.Globalization;
using System.Text.RegularExpressions;
using Grubbling.Heat;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Outlook;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Rules;
using Grubbling.Weather;

namespace Grubbling.DayPlans;

// Builds what the AI reads for the day plan from facts code already has: the prices, the active adjustments and the
// home's devices. No Home Assistant call happens here, so the caller reads the home once and passes it in. Pure.
public static class DayPlanInputBuilder
{
    const string NowFormat = "yyyy-MM-dd HH:mm";

    // Whole words only, so "minute" does not count as outdoor. An underscore or a space ends a word in an entity id or name.
    static readonly Regex OutdoorWord = new(@"(^|[^a-z])(outdoor|ute|utomhus)", RegexOptions.IgnoreCase);

    public static DayPlanInput Build(
        DateTimeOffset nowUtc,
        TimeZoneInfo zone,
        PriceList prices,
        List<Instruction> adjustments,
        Dictionary<string, HomeDevice> devices,
        string recentReviews,
        Dictionary<string, List<string>> lessons,
        string? happened = null,
        PriceForecast? forecast = null,
        Dictionary<string, decimal>? putBack = null,
        OutdoorForecast? outdoorForecast = null,
        List<HeatModel>? heatModels = null,
        List<MemoryNote>? notes = null,
        DayPlan? earlier = null,
        DaysAhead? daysAhead = null,
        Dictionary<string, QuotaStatus>? quotas = null,
        List<Handbook>? handbooks = null,
        SolarInput? solar = null,
        List<RunRecord>? runRecords = null)
    {
        var today = PriceTime.DateOf(nowUtc, zone);
        var days = DayPlanPrices.Days(prices, zone, today);

        return new DayPlanInput(
            Now: TimeZoneInfo.ConvertTime(nowUtc, zone).ToString(NowFormat, CultureInfo.InvariantCulture),
            Prices: days,
            Adjustments: adjustments.Select(instruction => AdjustmentOf(instruction, devices, lessons, putBack ?? [], quotas, handbooks ?? [], runRecords ?? [], nowUtc, zone)).ToList(),
            Outdoor: OutdoorSensors(devices, nowUtc, zone),
            RecentReviews: recentReviews,
            Event: happened,
            Forecast: ForecastOf(forecast, zone, today, days),
            OutdoorForecast: DayPlanOutdoor.ForecastOf(outdoorForecast, nowUtc, zone),
            Buildings: DayPlanOutdoor.BuildingsOf(heatModels ?? [], zone),
            HomeNotes: DayPlanOutdoor.NotesOf(notes ?? []),
            EarlierPlan: DayPlanEarlier.Of(earlier, nowUtc, zone),
            DaysAhead: DaysAheadText.LookOf(daysAhead, today, zone),
            Solar: solar);
    }

    // The forecast starts after the last day with published prices, so a day never has both.
    static ForecastInput? ForecastOf(PriceForecast? forecast, TimeZoneInfo zone, DateOnly today, List<DayPrices> days)
    {
        if (forecast is null)
        {
            return null;
        }

        var lastPublished = days.Count == 0 ? today : days[^1].Date;
        return DayPlanForecast.Of(forecast, zone, today, lastPublished);
    }

    static AdjustmentFacts AdjustmentOf(
        Instruction instruction,
        Dictionary<string, HomeDevice> devices,
        Dictionary<string, List<string>> lessons,
        Dictionary<string, decimal> putBack,
        Dictionary<string, QuotaStatus>? quotas,
        List<Handbook> handbooks,
        List<RunRecord> runRecords,
        DateTimeOffset nowUtc,
        TimeZoneInfo zone)
    {
        var adjustment = instruction.Adjustment!;
        var entityId = adjustment.EntityId ?? string.Empty;
        var device = devices.GetValueOrDefault(entityId);

        // A guard is optional, and the drafted JSON may write null for the list, which means no guard.
        var guards = (adjustment.GuardSensorIds ?? [])
            .Select(sensorId => ReadingOf(sensorId, devices, nowUtc, zone))
            .ToList();

        return new AdjustmentFacts(
            InstructionId: instruction.Id,
            EntityId: entityId,
            Name: device?.Name ?? entityId,
            Intent: adjustment.Intent,
            Text: instruction.Text,
            MinValue: adjustment.MinValue,
            MaxValue: adjustment.MaxValue,
            NormalValue: NormalOf(adjustment, entityId, putBack),
            CurrentSetting: device?.TargetTemperature,
            CurrentTemperature: device?.CurrentTemperature,
            GuardBelow: adjustment.GuardBelow,
            GuardSensors: guards,
            Lessons: lessons.GetValueOrDefault(instruction.Id) ?? [],
            ReadyBy: adjustment.ReadyBy ?? [],
            ReadyAtLeast: adjustment.ReadyAtLeast,
            Kind: entityId.Split('.')[0],
            Runs: RunsOf(adjustment.Runs, device, guards, StartedByCode(entityId, runRecords, nowUtc, zone)),
            OnWhenExpensive: adjustment.OnWhenExpensive ? true : null,
            Raise: adjustment.Raise is { } raise ? new RaiseFacts(raise.Step, raise.EveryMinutes) : null,
            GuardAbove: adjustment.GuardAbove,
            Quota: QuotaOf(instruction, quotas, zone),
            Handbook: HandbookOf(handbooks, entityId),
            PowerKw: device?.Profile?.PowerKw);
    }

    // The handbooks the device is part of: what belongs to it, and what to keep in mind. Null when it is in none.
    static List<string>? HandbookOf(List<Handbook> handbooks, string entityId)
    {
        var lines = HandbookStore.Of(handbooks, entityId)
            .SelectMany(HandbookText.Lines)
            .ToList();

        return lines.Count == 0 ? null : lines;
    }

    // The quota as the AI reads it, with the count of its period. Null for an adjustment without a quota, or when its count
    // was not read. Rounded to two decimals, so the AI does not read a long tail of digits.
    public static QuotaFacts? QuotaOf(Instruction instruction, Dictionary<string, QuotaStatus>? quotas, TimeZoneInfo zone)
    {
        var quota = instruction.Adjustment?.Quota;
        if (quota is null || quotas is null || !quotas.TryGetValue(instruction.Id, out var status))
        {
            return null;
        }

        var perHour = quota.Unit == QuotaUnits.Hours || quota.PerHour <= 0 ? 1m : quota.PerHour;
        return new QuotaFacts(
            Amount: Math.Round(quota.Amount, 2),
            Unit: quota.Unit,
            EveryDays: quota.EveryDays,
            PeriodEnd: TimeZoneInfo.ConvertTime(status.Period.EndUtc, zone).ToString(NowFormat, CultureInfo.InvariantCulture),
            Done: Math.Round(status.Done, 2),
            Left: Math.Round(status.Left, 2),
            HoursNeeded: status.HoursNeeded,
            HoursLeft: status.HoursLeft,
            PerHour: Math.Round(perHour, 2));
    }

    // The user's own normal setting wins. Without one, a change that is running knows the setting it goes back to, which
    // the device no longer shows. Null when neither is known: the setting the device has when a change starts.
    static decimal? NormalOf(Adjustment adjustment, string entityId, Dictionary<string, decimal> putBack)
    {
        if (adjustment.NormalValue is { } normal)
        {
            return normal;
        }

        return putBack.TryGetValue(entityId, out var value) ? value : null;
    }

    // A device is on in any mode but off. One the home does not show, or shows as unavailable, counts as off. Its
    // temperature is the average of the guard sensors, the way RunTemperature reads it when it switches.
    static RunFacts? RunsOf(AdjustmentRuns? runs, HomeDevice? device, List<SensorReading> guards, List<string>? startedByCode)
    {
        if (runs is null)
        {
            return null;
        }

        var isOn = device is not null && device.State != "off" && !StateValues.IsPlaceholder(device.State);
        var rest = (int)AdjustmentRuns.Rest.TotalMinutes;
        var values = guards
            .Where(guard => guard.Value is not null && !guard.Stale)
            .Select(guard => guard.Value!.Value)
            .ToList();
        decimal? temperature = values.Count == 0 ? null : Math.Round(values.Average(), 1);

        return new RunFacts(runs.OnMode, runs.MaxMinutes, runs.CheapMaxMinutes, rest, isOn, temperature, startedByCode);
    }

    // A record is only written when a run starts or ends, so old starts are dropped here too.
    static List<string>? StartedByCode(string entityId, List<RunRecord> records, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        var starts = records
            .Where(record => record.EntityId == entityId)
            .SelectMany(record => record.OwnStartsUtc)
            .Where(start => nowUtc - start < RunSwitcher.OwnStartsKept)
            .Select(start => TimeZoneInfo.ConvertTime(start, zone).ToString(NowFormat, CultureInfo.InvariantCulture))
            .ToList();

        return starts.Count == 0 ? null : starts;
    }

    // Outdoor sensors are picked by name, because Home Assistant has no outdoor flag. Sorted by entity id, so the input is the same each time.
    static List<SensorReading> OutdoorSensors(Dictionary<string, HomeDevice> devices, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        return devices.Values
            .Where(IsOutdoorTemperature)
            .OrderBy(device => device.EntityId, StringComparer.Ordinal)
            .Select(device => ReadingOf(device.EntityId, devices, nowUtc, zone))
            .ToList();
    }

    static bool IsOutdoorTemperature(HomeDevice device)
    {
        if (device.Domain != "sensor" || device.DeviceClass != "temperature")
        {
            return false;
        }

        return OutdoorWord.IsMatch(device.EntityId) || OutdoorWord.IsMatch(device.Name);
    }

    // A sensor the home does not show still gets a row, so the AI sees it is missing instead of silently losing it.
    // A water tank as a guard reads its own temperature, not its state, which is a mode (see DeviceReadings).
    // A sensor is stale after the same time the switcher leaves it out of the average (RunTemperature).
    static SensorReading ReadingOf(string entityId, Dictionary<string, HomeDevice> devices, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        if (!devices.TryGetValue(entityId, out var device))
        {
            return new SensorReading(entityId, entityId, null);
        }

        var value = DeviceReadings.KeepsOwnTemperature(device.Domain)
            ? device.CurrentTemperature
            : StateValues.NumberOf(device.State);

        var seen = device.LastSeenUtc;
        if (seen == default)
        {
            return new SensorReading(device.EntityId, device.Name, value);
        }

        var updated = TimeZoneInfo.ConvertTime(seen, zone).ToString(NowFormat, CultureInfo.InvariantCulture);
        var stale = nowUtc - seen > RunTemperature.StaleAfter;
        return new SensorReading(device.EntityId, device.Name, value, updated, stale);
    }

}
