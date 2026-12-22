using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Tests.Fakes;

// The real app with a fake Home Assistant that has one water heater, a Nordpool price sensor, a time zone and a
// history. Tests change the home through the routes, and move the clock through Time.
// All times in the tests are UTC. In November Stockholm is one hour ahead, so 06:30 local is 05:30 UTC.
public sealed class PlannerRig : IAsyncDisposable
{
    public const string Heater = "switch.water_heater";
    static readonly TimeZoneInfo HomeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");
    public const string Sensor = "sensor.nordpool";

    const string SensorRoute = "/api/states/" + Sensor;
    public const string HeaterRoute = "/api/states/" + Heater;
    const string HistoryRoute = "/api/history/period/*";

    // What the sensor reports now, and the lists it holds. Kept so a state change keeps the same prices.
    string sensorState = "0.90";
    List<object> todayList = [];
    List<object> tomorrowList = [];

    // 2026-11-06 10:00 UTC is Friday 11:00 in Stockholm.
    public static readonly DateTimeOffset NowUtc = new(2026, 11, 6, 10, 0, 0, TimeSpan.Zero);

    // Local midnight on Friday and on Saturday, in UTC. Each day's hourly prices start here.
    public static readonly DateTimeOffset FridayStartUtc = new(2026, 11, 5, 23, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset SaturdayStartUtc = new(2026, 11, 6, 23, 0, 0, TimeSpan.Zero);

    // changeSettings lets a test change the settings before the app starts, such as turning dry run on.
    public PlannerRig(DateTimeOffset? nowUtc = null, Action<GrubblingSettings>? changeSettings = null)
    {
        Time = new ManualTimeProvider(nowUtc ?? NowUtc);
        Routes = new Dictionary<string, FakeRoute>
        {
            ["/api/config"] = new FakeRoute(HttpStatusCode.OK, "{\"time_zone\":\"Europe/Stockholm\"}"),
            // A template answers with text. Empty means "nothing", so areas and the sensor's integration are not found.
            ["/api/template"] = new FakeRoute(HttpStatusCode.OK, string.Empty),
            [HeaterRoute] = new FakeRoute(HttpStatusCode.OK, DeviceJson("off")),
            [SensorRoute] = new FakeRoute(HttpStatusCode.OK, PriceSensorJson(new List<object>(), new List<object>(), sensorState)),
            [HistoryRoute] = new FakeRoute(HttpStatusCode.OK, "[]")
        };

        App = new GrubblingAppFactory(HttpStatusCode.OK, "[]", Routes) { Time = Time, ChangeSettings = changeSettings };

        MarkYesterdayReviewed(App, NowUtc);
    }

    public GrubblingAppFactory App { get; }

    public ManualTimeProvider Time { get; }

    public Dictionary<string, FakeRoute> Routes { get; }

    public T Get<T>() where T : notnull
    {
        return App.Services.GetRequiredService<T>();
    }

    // Sets the price sensor of the home and what it reports now. A null day is not published yet, so it is missing.
    public async Task UsePricesAsync(decimal[]? friday, decimal[]? saturday)
    {
        await Get<HomeStore>().SetPriceSensorAsync(Sensor);

        todayList = Hourly(FridayStartUtc, friday);
        tomorrowList = Hourly(SaturdayStartUtc, saturday);
        Routes[SensorRoute].Replace(PriceSensorJson(todayList, tomorrowList, sensorState));
    }

    // Changes the state the sensor reports now, such as "unavailable" or a number that no longer matches the prices.
    public void SetSensorState(string state)
    {
        sensorState = state;
        Routes[SensorRoute].Replace(PriceSensorJson(todayList, tomorrowList, sensorState));
    }

    public void SetDeviceState(string state, DateTimeOffset? changedUtc = null)
    {
        Routes[HeaterRoute].Replace(DeviceJson(state, changedUtc));
    }

    // The clock is past 01:00, so yesterday's daily review would be made on the first planner pass, and it would ask the
    // AI. Most tests are not about the review, so yesterday already has one. Tests of the review clear it (ForgetReviews).
    public static void MarkYesterdayReviewed(GrubblingAppFactory app, DateTimeOffset nowUtc)
    {
        var yesterday = ReviewClock.LocalDay(nowUtc, HomeZone).AddDays(-1);
        WriteReviews(app, new ReviewData { Days = [new DayReview { Day = yesterday, Score = "Reviewed already.", CreatedUtc = nowUtc }] });
    }

    // Clears the daily reviews, so the next planner pass makes the review of yesterday again.
    public void ForgetReviews()
    {
        WriteReviews(App, new ReviewData());
    }

    // Writes reviews.json directly. The store reads the file on every call, so the app sees the change at once.
    public static void WriteReviews(GrubblingAppFactory app, ReviewData data)
    {
        Directory.CreateDirectory(app.DataDirectory);
        var json = JsonSerializer.Serialize(data, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        File.WriteAllText(Path.Combine(app.DataDirectory, "reviews.json"), json);
    }

    public void SetHistory(string json)
    {
        Routes[HistoryRoute].Replace(json);
    }

    public void SetHistoryFailure()
    {
        Routes[HistoryRoute].Replace((HttpStatusCode.InternalServerError, "{}"));
    }

    // Saves a goal for the water heater and returns it. The instance has the stored version, so it can be saved again.
    // The goal counts as switched on a week before NowUtc, so the deadlines of the last two days are all checked.
    public async Task<Instruction> SaveGoalAsync(
        decimal runHours = 2,
        string[]? readyBy = null,
        string status = InstructionStatus.Active,
        string entityId = Heater,
        DateTimeOffset? activatedUtc = null,
        bool oneRun = false)
    {
        var instruction = new Instruction
        {
            Text = "Water heater ready in the morning",
            Summary = "Water heater ready in the morning",
            Status = status,
            ActivatedUtc = activatedUtc ?? NowUtc.AddDays(-7),
            Goal = new Goal
            {
                EntityId = entityId,
                RunHours = runHours,
                ReadyBy = (readyBy ?? ["06:30"]).ToList(),
                OneRun = oneRun
            }
        };

        await Get<InstructionStore>().SaveAsync(instruction);
        return instruction;
    }

    public async Task<List<PlannedAction>> PlannedAsync()
    {
        return await Get<PlanQueue>().ListAsync();
    }

    // The planner's entries in the action log, oldest first.
    public async Task<List<LogEntry>> PlanLogAsync()
    {
        var newestFirst = await Get<ActionLog>().ListAsync(ActionLog.MaxEntries);
        return newestFirst
            .Where(entry => entry.Kind == LogKinds.Plan)
            .Reverse()
            .ToList();
    }

    // Twenty-four hourly prices for one local day. The hours given take their own price, the rest take fill.
    public static decimal[] Day(decimal fill, params (int Hour, decimal Price)[] changes)
    {
        var prices = Enumerable.Repeat(fill, 24).ToArray();
        foreach (var (hour, price) in changes)
        {
            prices[hour] = price;
        }

        return prices;
    }

    // A time in November 2026, in UTC.
    public static DateTimeOffset Utc(int day, int hour, int minute = 0)
    {
        return new DateTimeOffset(2026, 11, day, hour, minute, 0, TimeSpan.Zero);
    }

    // Home Assistant's history for the water heater: one list of states, oldest first.
    public static string History(params (string State, DateTimeOffset Changed)[] changes)
    {
        var states = changes.Select(change => new { state = change.State, last_changed = change.Changed }).ToList();
        return JsonSerializer.Serialize(new[] { states });
    }

    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
    }

    // One hour per price. Nordpool gives a start, an end and a value for each slot.
    static List<object> Hourly(DateTimeOffset startUtc, decimal[]? prices)
    {
        var slots = new List<object>();
        if (prices is null)
        {
            return slots;
        }

        for (var i = 0; i < prices.Length; i++)
        {
            var start = startUtc.AddHours(i);
            slots.Add(new { start, end = start.AddHours(1), value = prices[i] });
        }

        return slots;
    }

    static string PriceSensorJson(List<object> today, List<object> tomorrow, string state)
    {
        return JsonSerializer.Serialize(new
        {
            entity_id = Sensor,
            state,
            attributes = new
            {
                friendly_name = "Nordpool",
                unit_of_measurement = "SEK/kWh",
                raw_today = today,
                raw_tomorrow = tomorrow
            }
        });
    }

    // last_changed is left out unless a test gives it, so the planner sees a missing value, as it does for old states.
    static string DeviceJson(string state, DateTimeOffset? changedUtc = null)
    {
        var device = new Dictionary<string, object?>
        {
            ["entity_id"] = Heater,
            ["state"] = state,
            ["attributes"] = new { friendly_name = "Water heater" }
        };

        if (changedUtc is { } changed)
        {
            device["last_changed"] = changed;
        }

        return JsonSerializer.Serialize(device);
    }
}
