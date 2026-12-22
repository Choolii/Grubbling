using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;

namespace Grubbling.Tests.Simulation;

// Runs the real app over simulated days with one heat pump that the day plan adjusts. The fake AI lowers it in both price
// peaks of each day in the prices it is sent, so a test knows what the heat pump should be set to at any time. Every quarter
// hour makes the same two calls as the background services: the executor's tick and the planner's pass.
public sealed class DayPlanSimulation : IAsyncDisposable
{
    public const string HeatPump = "climate.heat_pump";
    public const string LivingRoom = "sensor.living_room";
    public const decimal Normal = 20m;
    public const decimal Lowered = 18m;

    static readonly TimeSpan Step = TimeSpan.FromMinutes(15);

    readonly ManualTimeProvider time;
    readonly GrubblingAppFactory app;
    readonly TickWindow window = new();
    string instructionId = string.Empty;

    DayPlanSimulation(DateTimeOffset start)
    {
        time = new ManualTimeProvider(start);
        Home = new FakeHome(time, PriceScenario.Normal());
        app = new GrubblingAppFactory(HttpStatusCode.OK, "[]")
        {
            Time = time,
            HomeAnswer = Home.Answer,
            LlmAnswer = AnswerAi,
            ChangeSettings = settings => settings.DryRun = false
        };
    }

    public FakeHome Home { get; }

    // False makes every call to the AI fail, as when the provider is down.
    public bool AiAnswers { get; set; } = true;

    // What the heat pump was set to after each step.
    public List<Reading> Readings { get; } = [];

    public static async Task<DayPlanSimulation> StartAsync(DateOnly firstDay)
    {
        var simulation = new DayPlanSimulation(SimulationClock.Midnight(firstDay));
        await simulation.SetUpAsync();
        return simulation;
    }

    public async Task RunUntilAsync(DateTimeOffset until)
    {
        while (time.Now < until)
        {
            var span = window.Advance(SimulationClock.ToLocal(time.Now).DateTime);
            if (span is var (from, to))
            {
                await app.Services.GetRequiredService<ExecutorService>().RunTickAsync(from, to);
            }

            await app.Services.GetRequiredService<PlannerService>().PlanDueAsync();
            Readings.Add(new Reading(time.Now, Home.SettingOf(HeatPump)));
            time.Now += Step;
        }
    }

    // The price peaks of the scenario: 07 to 09, and 17 to 20, in local time.
    public static bool IsPeak(DateTimeOffset utc)
    {
        return SimulationClock.ToLocal(utc).Hour is 7 or 8 or 17 or 18 or 19;
    }

    public async ValueTask DisposeAsync()
    {
        await app.DisposeAsync();
    }

    async Task SetUpAsync()
    {
        Home.AddHeatPump(HeatPump, Normal);
        Home.SetTemperature(LivingRoom, "21.0");
        await app.Services.GetRequiredService<HomeStore>().SetPriceSensorAsync(PriceScenario.SensorId);

        var instruction = new Instruction
        {
            Text = "Lower the heat pump when it is expensive",
            Status = InstructionStatus.Active,
            ActivatedUtc = time.Now,
            Adjustment = new Adjustment
            {
                EntityId = HeatPump,
                MinValue = 17,
                MaxValue = 21,
                GuardSensorIds = [LivingRoom],
                GuardBelow = 19,
                Intent = "Save money when electricity is expensive"
            }
        };

        await app.Services.GetRequiredService<InstructionStore>().SaveAsync(instruction);
        instructionId = instruction.Id;
    }

    // Only the day plan is answered. The other AI jobs, such as the daily review, get a failure, which they must live with.
    (HttpStatusCode Status, string Body) AnswerAi(FakeHttpHandler request)
    {
        if (!AiAnswers || !request.Body.Contains("You plan today for a home", StringComparison.Ordinal))
        {
            return (HttpStatusCode.ServiceUnavailable, "{}");
        }

        using var input = FakeLlm.InputSent(request.Body);
        var steps = new List<object>();
        foreach (var day in input.RootElement.GetProperty("prices").EnumerateArray())
        {
            var date = day.GetProperty("date").GetString()!;
            steps.Add(Lower(date, "07:00", "09:00"));
            steps.Add(Lower(date, "17:00", "20:00"));
        }

        var plan = JsonSerializer.Serialize(new { outlook = "Two peaks.", steps, watch = Array.Empty<object>() });
        return (HttpStatusCode.OK, FakeLlm.Completions(plan)[0]);
    }

    object Lower(string date, string start, string end)
    {
        return new { instructionId, date, start, end, value = Lowered, reason = "Price peak" };
    }

    public sealed record Reading(DateTimeOffset AtUtc, decimal Setting);
}
