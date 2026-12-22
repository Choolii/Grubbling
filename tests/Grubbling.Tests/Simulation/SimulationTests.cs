using Xunit;
using Xunit.Abstractions;

namespace Grubbling.Tests.Simulation;

// The planner and the executor run for simulated weeks against a fake home. Each test prints one line per device per
// day, so the run can be read, and then checks it: every deadline met, no overrun, no run on a day the goal does not
// cover, nothing left on after a block, the cost, and no flapping.
public sealed class SimulationTests(ITestOutputHelper output)
{
    const int WeekDays = 7;

    static readonly DateOnly Monday = new(2026, 11, 9);

    static readonly DeviceGoal WaterHeater = new("Water heater", "switch.water_heater", 2m, ["06:30"]);

    static readonly DeviceGoal Dishwasher = new("Dishwasher", "switch.dishwasher", 2m, ["07:00"], OneRun: true);

    [Fact]
    public async Task WaterHeaterIsReadyBy0630EveryDay_WithNormalPrices()
    {
        await using var home = await HomeSimulation.StartAsync(PriceScenario.Normal(), Monday, WeekDays, WaterHeater);
        await home.RunAsync();

        var deadlines = home.Deadlines();
        var costs = CostCheck.Compare(home, deadlines);
        WriteReport(home.Scenario, home, deadlines, costs);
        Assert.Empty(await SimulationChecks.RunAllAsync(home, deadlines, costs));

        // Every deadline of the week was checked exactly once, and each one was met at the best price.
        var checks = await home.ChecksAsync(WaterHeater);
        Assert.Equal(
            deadlines.Select(deadline => deadline.Window.DeadlineUtc).Order(),
            checks.Select(check => check.DeadlineUtc).Order());
        Assert.All(checks, check => Assert.True(check.Met));
        Assert.All(checks, check => Assert.Equal(check.AveragePrice, check.BestAveragePrice));
    }

    [Fact]
    public async Task WaterHeaterIsReadyBy0630_WhenTomorrowsPricesComeOutLate()
    {
        await RunAndCheckAsync(PriceScenario.TomorrowLate(), Monday, WaterHeater);
    }

    [Fact]
    public async Task WaterHeaterIsReadyBy0630_WhenOneDaysPricesNeverComeOut()
    {
        // Thursday's prices never come out, so Thursday's deadline is met by the fallback.
        await RunAndCheckAsync(PriceScenario.TomorrowMissing(new DateOnly(2026, 11, 12)), Monday, WaterHeater);
    }

    [Fact]
    public async Task WaterHeaterIsReadyBy0630_WhenThePriceIsFlat()
    {
        await RunAndCheckAsync(PriceScenario.Flat(), Monday, WaterHeater);
    }

    [Fact]
    public async Task WaterHeaterIsReadyBy0630_WhenPricesAreNegativeAtNoon()
    {
        await RunAndCheckAsync(PriceScenario.Negative(), Monday, WaterHeater);
    }

    [Fact]
    public async Task WaterHeaterIsReadyBy0630_WhenOneHourOfTheCheapNightIsVeryExpensive()
    {
        await RunAndCheckAsync(PriceScenario.Spike(), Monday, WaterHeater);
    }

    // The 06:30 run is at 02:00, as it should be. The 18:00 run could be split into 06:30 to 07:00 and 09:00 to 10:30, which
    // is 0.05 SEK cheaper than one run at 09:00 to 11:00. The planner keeps the one run, because a split must save 10% to
    // be worth the extra switches.
    [Fact]
    public async Task WaterHeaterIsReadyBy0630AndBy1800_OnOneDevice()
    {
        var heater = new DeviceGoal("Water heater", "switch.water_heater", 2m, ["06:30", "18:00"]);

        await RunAndCheckAsync(PriceScenario.Normal(), Monday, heater);
    }

    // A planner pass can find a turn_off that is due but not yet run by the executor. The planner must keep it, or the
    // heater stays on. The simulation hits this every time when the planner runs first in a step. The real timers hit it
    // only when a pass falls between a due turn_off and the executor's next tick.
    [Fact]
    public async Task WaterHeaterTurnsOff_WhenThePlannerRunsBeforeTheExecutorInAStep()
    {
        await using var home = await HomeSimulation.StartAsync(PriceScenario.Normal(), Monday, 1, WaterHeater);
        home.PlannerRunsFirst = true;
        await home.RunAsync();

        Assert.Equal("off", home.Home.StateOf(WaterHeater.EntityId));
    }

    // The checks also fail any run on Saturday or Sunday, so the weekday-only goal is checked to stay idle at the weekend.
    [Fact]
    public async Task EvChargerCharges4HoursBy0700_OnWeekdaysOnly()
    {
        var charger = new DeviceGoal("EV charger", "switch.ev_charger", 4m, ["07:00"], ["mon", "tue", "wed", "thu", "fri"]);

        await RunAndCheckAsync(PriceScenario.Normal(), Monday, charger);
    }

    [Fact]
    public async Task WaterHeaterIsReadyBy0630_InTheWeekTheClocksGoForward()
    {
        // The clocks go forward at 02:00 on Sunday 2026-03-29.
        await RunAndCheckAsync(PriceScenario.Normal(), new DateOnly(2026, 3, 23), WaterHeater);
    }

    [Fact]
    public async Task WaterHeaterIsReadyBy0630_InTheWeekTheClocksGoBack()
    {
        // The clocks go back at 03:00 on Sunday 2026-10-25.
        await RunAndCheckAsync(PriceScenario.Normal(), new DateOnly(2026, 10, 19), WaterHeater);
    }

    // Thursday's prices never come out, so the planner waits. Its retry is 2 h 06 min before the 06:30 deadline, which is
    // 04:24, not on a quarter hour. The planner must be run at 04:24, so the retry is not pushed to the next quarter hour.
    [Fact]
    public async Task WaterHeaterWithRunHours1Point1_IsPlannedAtItsRetryTime()
    {
        var heater = new DeviceGoal("Water heater", "switch.water_heater", 1.1m, ["06:30"]);
        await using var home = await HomeSimulation.StartAsync(PriceScenario.TomorrowMissing(new DateOnly(2026, 11, 12)), Monday, WeekDays, heater);
        await home.RunAsync();

        var deadlines = home.Deadlines();
        var costs = CostCheck.Compare(home, deadlines);
        WriteReport(home.Scenario, home, deadlines, costs);

        Assert.Contains(SimulationClock.At(new DateOnly(2026, 11, 12), new TimeOnly(4, 24)), await home.PlanTimesAsync());
        Assert.Empty(await SimulationChecks.RunAllAsync(home, deadlines, costs));
    }

    async Task RunAndCheckAsync(PriceScenario scenario, DateOnly firstDay, params DeviceGoal[] goals)
    {
        await using var home = await HomeSimulation.StartAsync(scenario, firstDay, WeekDays, goals);
        await home.RunAsync();

        var deadlines = home.Deadlines();
        var costs = CostCheck.Compare(home, deadlines);
        WriteReport(scenario, home, deadlines, costs);

        var failures = await SimulationChecks.RunAllAsync(home, deadlines, costs);
        Assert.Empty(failures);
    }

    // A dishwasher's 2 h program must run in one go, by 07:00 every day. On Monday at 02:30 the prices of 04:00 and 05:00
    // rise while the cheap run from 02:00 is under way. The run is kept as it is, so it still ends at 04:00.
    [Fact]
    public async Task Dishwasher_RunsItsProgramInOneGo_WhenThePriceRisesDuringTheCheapRun()
    {
        var prices = PriceScenario.Normal().ChangedAt(SimulationClock.At(Monday, new TimeOnly(2, 30)), (4, 3.00m), (5, 3.00m));
        await using var home = await HomeSimulation.StartAsync(prices, Monday, WeekDays, Dishwasher);
        await home.RunAsync();

        var mondayRun = RunPeriods.Of(home.Home.History(Dishwasher.EntityId), home.End)[0];
        Assert.Equal(SimulationClock.At(Monday, new TimeOnly(2, 0)), mondayRun.Start);
        Assert.Equal(SimulationClock.At(Monday, new TimeOnly(4, 0)), mondayRun.End);
        await AssertOneRunAsync(home);
    }

    // The cheapest single run is 04:00 to 06:00 when the spike is at 03:00. On Monday at 04:30 the price of 06:00 rises
    // while that run is under way, so a replan would move the run to 04:30. The run is kept as it is.
    [Fact]
    public async Task Dishwasher_RunsItsProgramInOneGo_WhenThePriceRisesDuringTheRunInTheSpike()
    {
        var prices = PriceScenario.Spike().ChangedAt(SimulationClock.At(Monday, new TimeOnly(4, 30)), (6, 3.00m));
        await using var home = await HomeSimulation.StartAsync(prices, Monday, WeekDays, Dishwasher);
        await home.RunAsync();

        var mondayRun = RunPeriods.Of(home.Home.History(Dishwasher.EntityId), home.End)[0];
        Assert.Equal(SimulationClock.At(Monday, new TimeOnly(4, 0)), mondayRun.Start);
        Assert.Equal(SimulationClock.At(Monday, new TimeOnly(6, 0)), mondayRun.End);
        await AssertOneRunAsync(home);
    }

    // A dishwasher is started by hand at 20:00 and its program runs until 01:30, which is 5.5 h. The goal asks for 2 h and
    // the override lasts 3 h, so the program runs past both. Grubbling never switches it off during the program, and it
    // does not plan again on every step.
    [Fact]
    public async Task Dishwasher_StartedByHand_IsNeverSwitchedOffDuringItsProgram()
    {
        await using var home = await HomeSimulation.StartAsync(PriceScenario.Normal(), Monday, WeekDays, Dishwasher);
        var started = SimulationClock.At(Monday, new TimeOnly(20, 0));
        var ended = SimulationClock.At(Monday.AddDays(1), new TimeOnly(1, 30));

        await home.RunUntilAsync(started);
        await home.ExecutorHearsAsync(home.Home.ChangeByHand(Dishwasher.EntityId, "on"));
        await home.RunUntilAsync(ended);
        var plansDuringProgram = (await home.PlanTimesAsync()).Count(time => time >= started && time < ended);

        // The program ends, and the dishwasher switches itself off. Grubbling does not hear it, so no override is started.
        home.Home.ChangeByHand(Dishwasher.EntityId, "off");
        await home.RunAsync();

        var program = RunPeriods.Of(home.Home.History(Dishwasher.EntityId), home.End).Single(run => run.Start == started);
        Assert.Equal(ended, program.End);

        var offCalls = home.Home.Calls.Where(call =>
            call.Service == "switch.turn_off" && call.AtUtc >= started && call.AtUtc < ended);
        Assert.Empty(offCalls);

        // Plans come from the override starting, the override ending, and midnight. Nothing else replans during the program.
        Assert.True(plansDuringProgram <= 3, $"The planner made {plansDuringProgram} plans during the program.");
    }

    async Task AssertOneRunAsync(HomeSimulation home)
    {
        var deadlines = home.Deadlines();
        var costs = CostCheck.Compare(home, deadlines);
        WriteReport(home.Scenario, home, deadlines, costs);

        var failures = await SimulationChecks.RunAllAsync(home, deadlines, costs);
        failures.AddRange(OneRunChecks.Failures(home, deadlines));
        Assert.Empty(failures);
    }

    void WriteReport(PriceScenario scenario, HomeSimulation home, IReadOnlyList<DeadlineResult> deadlines, List<CostCase> costs)
    {
        output.WriteLine($"Prices: {scenario.Name}");
        foreach (var line in DailyReport.Lines(home, deadlines))
        {
            output.WriteLine(line);
        }

        foreach (var note in CostCheck.Notes(costs))
        {
            output.WriteLine(note);
        }
    }
}
