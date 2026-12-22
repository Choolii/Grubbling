using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Grubbling.Checks;
using Grubbling.Executor;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;

namespace Grubbling.Tests.Simulation;

// Runs the real app over simulated days, against a FakeHome. Each step makes the two calls the background services make
// on their timers: the executor's tick for the time since the last step, and the planner's pass. The timers themselves
// do not run, and the dry run is off, so the fake switches really change.
//
// Not covered: state-change events. ManualChangeHandler and OverrideTracker never hear about a switch that someone else
// changed, so manual overrides are not exercised. The action log fallback for run time (LoggedRunTime) is unused,
// because the fake home always has a history. Executor lag and HTTP latency are not simulated: every call answers at
// once and the clock stands still during a step. So a result here says what the planner and the executor do when the
// home answers at once and every timer fires on time.
public sealed class HomeSimulation : IAsyncDisposable
{
    // Between two steps nothing the planner or the executor does can change, so the simulation does not look in between.
    // The planner reacts to a planned action coming due, to the prices coming out, to midnight and to a retry. The first
    // three fall on a quarter hour, or on the minute of a planned action. A retry falls on its own minute, so the
    // simulation also stops at the earliest retry the planner has.
    static readonly TimeSpan QuarterHour = TimeSpan.FromMinutes(15);

    readonly ManualTimeProvider time;
    readonly GrubblingAppFactory app;
    readonly TickWindow window = new();
    readonly List<DeviceGoal> goals;

    // The instruction id of each goal, by its entity, so the checks of one goal can be read back.
    readonly Dictionary<string, string> instructionIds = [];

    HomeSimulation(PriceScenario scenario, DateOnly firstDay, int days, IEnumerable<DeviceGoal> goals)
    {
        Scenario = scenario;
        FirstDay = firstDay;
        DayCount = days;
        Start = SimulationClock.Midnight(firstDay);
        End = SimulationClock.Midnight(firstDay.AddDays(days));
        this.goals = goals.ToList();

        time = new ManualTimeProvider(Start);
        Home = new FakeHome(time, scenario);
        app = new GrubblingAppFactory(HttpStatusCode.OK, "[]")
        {
            Time = time,
            HomeAnswer = Home.Answer,
            ChangeSettings = settings => settings.DryRun = false
        };
    }

    public PriceScenario Scenario { get; }

    public FakeHome Home { get; }

    public DateOnly FirstDay { get; }

    public int DayCount { get; }

    public DateTimeOffset Start { get; }

    public DateTimeOffset End { get; }

    public IReadOnlyList<DeviceGoal> Goals => goals;

    public IEnumerable<DateOnly> Days => Enumerable.Range(0, DayCount).Select(offset => FirstDay.AddDays(offset));

    // The order of the two background calls within one step. By default the executor's tick runs first, because it fires
    // every 15 seconds and the planner once a minute, so a due action is usually run before the planner looks again.
    // The planner first is the order that loses a due turn_off. A test uses it to show that.
    public bool PlannerRunsFirst { get; set; }

    // Every planned turn_off that came due, after the step that ran it. StillOn is true when the device was left on.
    public List<BlockEnd> BlockEnds { get; } = [];

    // Starts a home for these days, with the goals saved as active and the switches off.
    public static async Task<HomeSimulation> StartAsync(PriceScenario scenario, DateOnly firstDay, int days, params DeviceGoal[] goals)
    {
        var simulation = new HomeSimulation(scenario, firstDay, days, goals);
        await simulation.SetUpAsync();
        return simulation;
    }

    // Steps from the current moment up to until, and stops there. A test changes the home by hand between two such runs.
    public async Task RunUntilAsync(DateTimeOffset until)
    {
        while (time.Now < until)
        {
            await StepAsync();

            var next = await NextStepAsync(time.Now);
            time.Now = next < until ? next : until;
        }
    }

    // The executor hears a change that a person made, the way it hears Home Assistant's state-change events.
    public async Task ExecutorHearsAsync(StateChange change)
    {
        await app.Services.GetRequiredService<ExecutorService>().HandleChangeAsync(change);
    }

    // Steps from the start to the end of the simulated days.
    public async Task RunAsync()
    {
        while (time.Now < End)
        {
            await StepAsync();

            var next = await NextStepAsync(time.Now);
            time.Now = next < End ? next : End;
        }
    }

    // Every deadline of every goal in the simulated days, with how long its device ran before it.
    public List<DeadlineResult> Deadlines()
    {
        var results = new List<DeadlineResult>();
        foreach (var goal in goals)
        {
            var runs = RunPeriods.Of(Home.History(goal.EntityId), End);

            foreach (var deadline in DeadlineWindows.For(goal, FirstDay, DayCount))
            {
                var onHours = RunPeriods.HoursIn(runs, deadline.StartUtc, deadline.DeadlineUtc);
                results.Add(new DeadlineResult(goal, deadline, onHours));
            }
        }

        return results;
    }

    public async Task<List<PlannedAction>> PlannedAsync()
    {
        return await app.Services.GetRequiredService<PlanQueue>().ListAsync();
    }

    // The moments the planner made a plan, as the action log records them.
    public async Task<List<DateTimeOffset>> PlanTimesAsync()
    {
        var entries = await app.Services.GetRequiredService<ActionLog>().ListAsync(ActionLog.MaxEntries);
        return entries
            .Where(entry => entry.Kind == LogKinds.Plan)
            .Select(entry => entry.TimeUtc)
            .ToList();
    }

    // The goal checks the planner wrote for one goal, newest first.
    public async Task<List<GoalCheck>> ChecksAsync(DeviceGoal goal)
    {
        var checks = app.Services.GetRequiredService<GoalCheckStore>();
        return await checks.ListAsync(instructionIds[goal.EntityId], GoalCheckStore.MaxEntries);
    }

    public async ValueTask DisposeAsync()
    {
        await app.DisposeAsync();
    }

    async Task SetUpAsync()
    {
        await app.Services.GetRequiredService<HomeStore>().SetPriceSensorAsync(PriceScenario.SensorId);
        var instructions = app.Services.GetRequiredService<InstructionStore>();

        // The home has been running the day before, so that day's prices were already read. The first deadline's window
        // starts the day before, so without them the check could not price it.
        await app.Services.GetRequiredService<PriceHistory>().MergeAsync(Scenario.Slots(Start.AddDays(-1), Start), "SEK/kWh");

        foreach (var goal in goals)
        {
            Home.AddSwitch(goal.EntityId);

            // The goals were switched on the day before the simulation, so every deadline of the simulated days is checked.
            var instruction = new Instruction
            {
                Text = goal.Name,
                Summary = goal.Name,
                Status = InstructionStatus.Active,
                ActivatedUtc = Start.AddDays(-1),
                Goal = goal.ToGoal()
            };

            await instructions.SaveAsync(instruction);
            instructionIds[goal.EntityId] = instruction.Id;
        }
    }

    // One step of the background services. The planned turn_offs that are due are noted first, so the step can be
    // checked afterwards: a device still on after its turn_off came due was left on.
    async Task StepAsync()
    {
        var due = await DueTurnOffsAsync();

        if (PlannerRunsFirst)
        {
            await PlanAsync();
            await TickAsync();
        }
        else
        {
            await TickAsync();
            await PlanAsync();
        }

        RecordBlockEnds(due);
    }

    async Task<List<PlannedAction>> DueTurnOffsAsync()
    {
        var now = time.GetUtcNow();
        var actions = await PlannedAsync();

        return actions
            .Where(action => action.AtUtc <= now && action.Service.EndsWith(".turn_off", StringComparison.Ordinal))
            .ToList();
    }

    void RecordBlockEnds(List<PlannedAction> due)
    {
        foreach (var action in due)
        {
            var entityId = action.EntityId!;
            BlockEnds.Add(new BlockEnd(action.AtUtc, entityId, Home.StateOf(entityId) == "on"));
        }
    }

    async Task TickAsync()
    {
        var span = window.Advance(SimulationClock.ToLocal(time.GetUtcNow()).DateTime);
        if (span is not null)
        {
            var (from, to) = span.Value;
            await app.Services.GetRequiredService<ExecutorService>().RunTickAsync(from, to);
        }
    }

    async Task PlanAsync()
    {
        await app.Services.GetRequiredService<PlannerService>().PlanDueAsync();
    }

    // The next step is the first of: a planned action after now, a retry the planner is waiting for, or the next quarter
    // hour. The quarter hours are counted on the clock, not from the last step, so a step for an action does not move them.
    async Task<DateTimeOffset> NextStepAsync(DateTimeOffset now)
    {
        var next = NextQuarterHour(now);

        var planned = (await PlannedAsync()).Select(action => action.AtUtc);
        var retries = app.Services.GetRequiredService<PlannerStatus>().List()
            .Where(plan => plan.RetryAtUtc is not null)
            .Select(plan => plan.RetryAtUtc!.Value);

        foreach (var when in planned.Concat(retries))
        {
            if (when > now && when < next)
            {
                next = when;
            }
        }

        return next;
    }

    // The first quarter hour after now, in UTC. Quarter hours in UTC are also quarter hours on the home's clock.
    static DateTimeOffset NextQuarterHour(DateTimeOffset now)
    {
        var ticks = QuarterHour.Ticks;
        return new DateTimeOffset((now.UtcTicks / ticks + 1) * ticks, TimeSpan.Zero);
    }

    // A planned turn_off that came due, and whether its device was still on after the step that ran it.
    public sealed record BlockEnd(DateTimeOffset AtUtc, string EntityId, bool StillOn);
}
