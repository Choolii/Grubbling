using Grubbling.DayPlans;
using Grubbling.HomeModel;
using Grubbling.Planner;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.DayPlans;

// What the AI reads, built from facts code already has. The prices are averaged per hour and split by local day.
public sealed class DayPlanInputBuilderTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    // 11:00 local on Friday 6 November.
    static readonly DateTimeOffset NowUtc = PlannerRig.NowUtc;

    [Fact]
    public void HourlyPrices_AreTheAverageOfTheQuarterHours()
    {
        // 12:00 to 12:59 local, four quarter-hour slots: 1, 2, 3 and 4.
        var prices = Prices(
            Slot(PlannerRig.Utc(6, 11, 0), 1m),
            Slot(PlannerRig.Utc(6, 11, 15), 2m),
            Slot(PlannerRig.Utc(6, 11, 30), 3m),
            Slot(PlannerRig.Utc(6, 11, 45), 4m));

        var day = Assert.Single(DayPlanPrices.Days(prices, Zone, new DateOnly(2026, 11, 6)));

        Assert.Equal(2.5m, day.Hours["12"]);
        Assert.Equal(2.5m, day.Min);
        Assert.Equal(2.5m, day.Max);
        Assert.Equal(2.5m, day.Median);
    }

    [Fact]
    public void TodayAndTomorrow_AreSplitByTheLocalDate()
    {
        var prices = Prices([.. Hours(PlannerRig.FridayStartUtc, 24, 1m), .. Hours(PlannerRig.SaturdayStartUtc, 24, 2m)]);

        var days = DayPlanPrices.Days(prices, Zone, new DateOnly(2026, 11, 6));

        Assert.Equal([new DateOnly(2026, 11, 6), new DateOnly(2026, 11, 7)], days.Select(day => day.Date));
        Assert.All(days, day => Assert.Equal(24, day.Hours.Count));
        Assert.Equal("SEK/kWh", days[1].Unit);
        Assert.Equal(2m, days[1].Min);
    }

    [Fact]
    public void YesterdaysPrices_AreLeftOut()
    {
        var prices = Prices([.. Hours(PlannerRig.FridayStartUtc.AddDays(-1), 24, 1m), .. Hours(PlannerRig.FridayStartUtc, 24, 1m)]);

        var days = DayPlanPrices.Days(prices, Zone, new DateOnly(2026, 11, 6));

        Assert.Equal([new DateOnly(2026, 11, 6)], days.Select(day => day.Date));
    }

    [Fact]
    public void MinMaxAndMedian_ComeFromTheHourlyAverages()
    {
        var prices = Prices(
            Slot(PlannerRig.Utc(6, 11, 0), 1m),
            Slot(PlannerRig.Utc(6, 12, 0), 5m),
            Slot(PlannerRig.Utc(6, 13, 0), 2m),
            Slot(PlannerRig.Utc(6, 14, 0), 9m));

        var day = Assert.Single(DayPlanPrices.Days(prices, Zone, new DateOnly(2026, 11, 6)));

        Assert.Equal(1m, day.Min);
        Assert.Equal(9m, day.Max);
        Assert.Equal(3.5m, day.Median);
    }

    [Fact]
    public void Build_SetsTheClockInTheHomesZone()
    {
        var input = Build(devices: []);

        Assert.Equal("2026-11-06 11:00", input.Now);
    }

    [Fact]
    public void OutdoorSensors_ArePickedByName_AndSortedByEntity()
    {
        var devices = Devices(
            Sensor("sensor.ute_temperatur", "Temperatur", "temperature", "-2.5"),
            Sensor("sensor.balkong", "Balkong utomhus", "temperature", "1.0"),
            Sensor("sensor.vardagsrum", "Vardagsrum", "temperature", "20.8"),
            Sensor("sensor.minute_temp", "Minute temp", "temperature", "3"),
            Sensor("sensor.ute_effekt", "Ute effekt", "power", "120"));

        var input = Build(devices: devices);

        Assert.Equal(["sensor.balkong", "sensor.ute_temperatur"], input.Outdoor.Select(sensor => sensor.EntityId));
    }

    [Fact]
    public void OutdoorSensors_AreEmpty_WhenThereAreNone()
    {
        var input = Build(devices: Devices(Sensor("sensor.vardagsrum", "Vardagsrum", "temperature", "20.8")));

        Assert.Empty(input.Outdoor);
    }

    [Fact]
    public void AnAdjustment_CarriesItsDeviceAndGuard_AsTheyAreNow()
    {
        var devices = Devices(
            Climate("climate.heat_pump", "Värmepump", current: 20.4m, target: 20m),
            Sensor("sensor.vardagsrum", "Vardagsrum", "temperature", "19.5"));

        var input = Build(devices: devices, instruction: ActiveAdjustment(guard: "sensor.vardagsrum"));

        var facts = Assert.Single(input.Adjustments);
        Assert.Equal("abc12345", facts.InstructionId);
        Assert.Equal("Värmepump", facts.Name);
        Assert.Equal(20m, facts.CurrentSetting);
        Assert.Equal(20.4m, facts.CurrentTemperature);
        Assert.Equal(19m, facts.GuardBelow);
        var guard = Assert.Single(facts.GuardSensors);
        Assert.Equal("Vardagsrum", guard.Name);
        Assert.Equal(19.5m, guard.Value);
    }

    [Fact]
    public void AGuardWithoutANumber_ReadsAsNull()
    {
        var devices = Devices(
            Climate("climate.heat_pump", "Värmepump", current: 20.4m, target: 20m),
            Sensor("sensor.vardagsrum", "Vardagsrum", "temperature", "unavailable"));

        var input = Build(devices: devices, instruction: ActiveAdjustment(guard: "sensor.vardagsrum"));

        Assert.Null(Assert.Single(Assert.Single(input.Adjustments).GuardSensors).Value);
    }

    [Fact]
    public void AGuardThatTheHomeDoesNotShow_KeepsItsRowWithoutAValue()
    {
        var input = Build(devices: [], instruction: ActiveAdjustment(guard: "sensor.gone"));

        var guard = Assert.Single(Assert.Single(input.Adjustments).GuardSensors);
        Assert.Equal("sensor.gone", guard.EntityId);
        Assert.Null(guard.Value);
    }

    [Fact]
    public void AnAdjustmentWithNoGuardList_HasNoGuardSensors()
    {
        var instruction = ActiveAdjustment(guard: null);
        instruction.Adjustment!.GuardSensorIds = null!;

        var input = Build(devices: [], instruction: instruction);

        Assert.Empty(Assert.Single(input.Adjustments).GuardSensors);
    }

    // A water tank as a guard reads its own temperature, because its state is a mode such as "electric".
    [Fact]
    public void AWaterTankAsGuard_ReadsItsOwnTemperature_NotItsState()
    {
        var tank = new HomeDevice
        {
            EntityId = "water_heater.tank",
            Name = "Hot water tank",
            Domain = "water_heater",
            State = "electric",
            TargetTemperature = 48m,
            CurrentTemperature = 47m
        };
        var instruction = ActiveAdjustment(guard: "water_heater.tank");
        instruction.Adjustment!.EntityId = "water_heater.tank";

        var input = Build(devices: Devices(tank), instruction: instruction);

        var guard = Assert.Single(Assert.Single(input.Adjustments).GuardSensors);
        Assert.Equal(47m, guard.Value);
    }

    // A cabin with one warm sensor by the floor heat and one cold: the AI reads the average, the number code goes by, so the
    // warm one alone does not look like the ceiling. A sensor without a number is left out of it.
    [Fact]
    public void ADeviceThatRunsInTurns_CarriesTheAverageOfItsGuards()
    {
        var devices = Devices(
            Climate("climate.heat_pump", "Stugans AC", current: 19m, target: 17m),
            Sensor("sensor.warm", "Bastu", "temperature", "23"),
            Sensor("sensor.cold", "Stuga", "temperature", "16"),
            Sensor("sensor.flat", "Tomt batteri", "temperature", "unavailable"));
        var instruction = ActiveAdjustment(guard: null);
        instruction.Adjustment!.GuardSensorIds = ["climate.heat_pump", "sensor.warm", "sensor.cold", "sensor.flat"];
        instruction.Adjustment.Runs = new AdjustmentRuns { OnMode = "heat", MaxMinutes = 45 };

        var input = Build(devices: devices, instruction: instruction);

        Assert.Equal(19.3m, Assert.Single(input.Adjustments).Runs!.Temperature);
    }

    // A sensor with a flat battery still shows its last number. The AI sees when it last reported and that it is stale,
    // and the average leaves it out: 23 and 16 give 19.5, the silent 30 does not count.
    [Fact]
    public void ASilentGuard_IsMarkedStale_AndLeftOutOfTheAverage()
    {
        var devices = Devices(
            Sensor("sensor.warm", "Bastu", "temperature", "23") with { LastSeenUtc = NowUtc.AddMinutes(-10) },
            Sensor("sensor.cold", "Stuga", "temperature", "16") with { LastSeenUtc = NowUtc.AddHours(-1) },
            Sensor("sensor.flat", "Tomt batteri", "temperature", "30") with { LastSeenUtc = NowUtc.AddHours(-7) });
        var instruction = ActiveAdjustment(guard: null);
        instruction.Adjustment!.GuardSensorIds = ["sensor.warm", "sensor.cold", "sensor.flat"];
        instruction.Adjustment.Runs = new AdjustmentRuns { OnMode = "heat", MaxMinutes = 45 };

        var facts = Assert.Single(Build(devices: devices, instruction: instruction).Adjustments);

        Assert.Equal(19.5m, facts.Runs!.Temperature);
        var flat = facts.GuardSensors.Single(guard => guard.EntityId == "sensor.flat");
        Assert.True(flat.Stale);
        Assert.Equal("2026-11-06 04:00", flat.Updated);
        Assert.False(facts.GuardSensors.Single(guard => guard.EntityId == "sensor.cold").Stale);
    }

    // The AI sees what kind of device it plans, and the times the device must be ready by.
    [Fact]
    public void AnAdjustment_CarriesItsKindAndReadyTimes()
    {
        var instruction = ActiveAdjustment(guard: null);
        instruction.Adjustment!.EntityId = "water_heater.tank";
        instruction.Adjustment.ReadyBy = ["06:30", "18:00"];
        instruction.Adjustment.ReadyAtLeast = 45m;

        var input = Build(devices: [], instruction: instruction);

        var facts = Assert.Single(input.Adjustments);
        Assert.Equal("water_heater", facts.Kind);
        Assert.Equal(["06:30", "18:00"], facts.ReadyBy);
        Assert.Equal(45m, facts.ReadyAtLeast);
    }

    // What earlier reviews taught about the adjustment goes to the AI, so it can weigh it.
    [Fact]
    public void Lessons_AreCarriedForTheirAdjustment()
    {
        var lessons = new Dictionary<string, List<string>> { ["abc12345"] = ["The bedroom is over 20.5 °C in the afternoon."] };

        var input = Build(devices: [], lessons: lessons);

        Assert.Equal(["The bedroom is over 20.5 °C in the afternoon."], Assert.Single(input.Adjustments).Lessons);
    }

    [Fact]
    public void Lessons_AreEmpty_WhenNothingIsLearnedYet()
    {
        var input = Build(devices: []);

        Assert.Empty(Assert.Single(input.Adjustments).Lessons);
    }

    // While a raise runs, the device shows the raised value. The setting it goes back to is the normal one.
    [Fact]
    public void ARunningChange_GivesTheSettingItGoesBackTo_AsTheNormalValue()
    {
        var putBack = new Dictionary<string, decimal> { ["climate.heat_pump"] = 20m };

        var input = Build(devices: [], putBack: putBack);

        Assert.Equal(20m, Assert.Single(input.Adjustments).NormalValue);
    }

    [Fact]
    public void TheUsersOwnNormalValue_WinsOverARunningChange()
    {
        var instruction = ActiveAdjustment(guard: null);
        instruction.Adjustment!.NormalValue = 21m;
        var putBack = new Dictionary<string, decimal> { ["climate.heat_pump"] = 20m };

        var input = Build(devices: [], instruction: instruction, putBack: putBack);

        Assert.Equal(21m, Assert.Single(input.Adjustments).NormalValue);
    }

    [Fact]
    public void WithNoChangeRunning_TheNormalValueStaysUnknown()
    {
        var input = Build(devices: []);

        Assert.Null(Assert.Single(input.Adjustments).NormalValue);
    }

    // A switch that may wait: 10 kWh in each week, 7 kW for the charger, with 6.5 kWh done and 3.5 kWh left.
    [Fact]
    public void AQuota_CarriesItsAmount_TheCountOfItsPeriod_AndTheHoursLeft()
    {
        var instruction = QuotaAdjustment(QuotaUnits.Kwh, perHour: 7m);
        var quotas = Counts(Status(done: 6.5m, left: 3.5m, hoursNeeded: 0.5m, hoursLeft: 100m));

        var input = Build(devices: [], instruction: instruction, quotas: quotas);

        var quota = Assert.Single(input.Adjustments).Quota;
        Assert.NotNull(quota);
        Assert.Equal(10m, quota.Amount);
        Assert.Equal(QuotaUnits.Kwh, quota.Unit);
        Assert.Equal(7, quota.EveryDays);
        Assert.Equal("2026-11-13 00:00", quota.PeriodEnd);
        Assert.Equal(6.5m, quota.Done);
        Assert.Equal(3.5m, quota.Left);
        Assert.Equal(0.5m, quota.HoursNeeded);
        Assert.Equal(100m, quota.HoursLeft);
        Assert.Equal(7m, quota.PerHour);
    }

    [Fact]
    public void AQuota_PerHourIsRoundedToTwoDecimals()
    {
        var instruction = QuotaAdjustment(QuotaUnits.Kwh, perHour: 7.256m);

        var input = Build(devices: [], instruction: instruction, quotas: Counts(Status(done: 0m, left: 10m, hoursNeeded: 1.5m, hoursLeft: 100m)));

        Assert.Equal(7.26m, Assert.Single(input.Adjustments).Quota!.PerHour);
    }

    // Hours are counted as the time the switch is on, so one hour gives one hour, whatever PerHour says.
    [Fact]
    public void AQuotaInHours_PerHourIsOne()
    {
        var instruction = QuotaAdjustment(QuotaUnits.Hours, perHour: 7m);

        var input = Build(devices: [], instruction: instruction, quotas: Counts(Status(done: 0m, left: 4m, hoursNeeded: 4m, hoursLeft: 100m)));

        Assert.Equal(1m, Assert.Single(input.Adjustments).Quota!.PerHour);
    }

    // An adjustment without a quota gets no quota facts, even when the counts hold a status for its id.
    [Fact]
    public void AnAdjustmentWithoutAQuota_HasNoQuotaFacts()
    {
        var quotas = Counts(Status(done: 0m, left: 10m, hoursNeeded: 1m, hoursLeft: 100m));

        var input = Build(devices: [], quotas: quotas);

        Assert.Null(Assert.Single(input.Adjustments).Quota);
    }

    // With no counts read, a quota has nothing to tell the AI, so it is left out rather than guessed.
    [Fact]
    public void AQuotaWithNoCounts_IsLeftOut()
    {
        var input = Build(devices: [], instruction: QuotaAdjustment(QuotaUnits.Kwh, perHour: 7m));

        Assert.Null(Assert.Single(input.Adjustments).Quota);
    }

    [Fact]
    public void WithoutAQuota_TheQuotaIsLeftOutOfTheJson()
    {
        var input = Build(devices: []);

        var json = System.Text.Json.JsonSerializer.Serialize(input);

        Assert.DoesNotContain("quota", json);
    }

    // The handbook the device is part of comes with the adjustment: what belongs to it, then the lines to keep in mind.
    [Fact]
    public void AnAdjustment_CarriesTheHandbookOfItsDevice()
    {
        var handbook = new Handbook
        {
            Name = "Heat pump",
            Parts =
            [
                new HandbookPart { EntityId = "climate.heat_pump", Role = HandbookRoles.Controls },
                new HandbookPart { EntityId = "sensor.plug_power", Role = HandbookRoles.ShowsEffect }
            ],
            Notes = [new HandbookNote { Text = "Turn it on with set_hvac_mode first." }]
        };
        var other = new Handbook { Name = "Car", Parts = [new HandbookPart { EntityId = "switch.charger" }] };

        var input = DayPlanInputBuilder.Build(
            NowUtc, Zone, Prices(Hours(PlannerRig.FridayStartUtc, 24, 1m)), [ActiveAdjustment(guard: null)], [], "Nothing yet.", [],
            handbooks: [handbook, other]);

        Assert.Equal(
            ["Heat pump: climate.heat_pump controls; sensor.plug_power shows whether it works.", "Turn it on with set_hvac_mode first."],
            input.Adjustments[0].Handbook);
    }

    [Fact]
    public void AnAdjustment_WithoutAHandbook_HasNone()
    {
        var input = Build([]);

        Assert.Null(input.Adjustments[0].Handbook);
    }

    [Fact]
    public void ADeviceThatRunsInTurns_IsToldWhenCodeStartedItInTheLastDay()
    {
        var instruction = ActiveAdjustment(guard: null);
        instruction.Adjustment!.Runs = new AdjustmentRuns { OnMode = "heat", MaxMinutes = 45 };
        var record = new RunRecord
        {
            EntityId = "climate.heat_pump",
            OwnStartsUtc = [NowUtc.AddHours(-30), NowUtc.AddHours(-2)]
        };

        var input = DayPlanInputBuilder.Build(
            NowUtc, Zone, Prices(Hours(PlannerRig.FridayStartUtc, 24, 1m)), [instruction], [], "Nothing yet.", [],
            runRecords: [record]);

        var started = Assert.Single(input.Adjustments[0].Runs!.StartedByCode!);
        Assert.Equal(TimeZoneInfo.ConvertTime(NowUtc.AddHours(-2), Zone).ToString("yyyy-MM-dd HH:mm"), started);
    }

    static DayPlanInput Build(
        Dictionary<string, HomeDevice> devices,
        Instruction? instruction = null,
        Dictionary<string, List<string>>? lessons = null,
        Dictionary<string, decimal>? putBack = null,
        Dictionary<string, QuotaStatus>? quotas = null)
    {
        return DayPlanInputBuilder.Build(
            NowUtc,
            Zone,
            Prices(Hours(PlannerRig.FridayStartUtc, 24, 1m)),
            [instruction ?? ActiveAdjustment(guard: null)],
            devices,
            "Nothing yet.",
            lessons ?? [],
            putBack: putBack,
            quotas: quotas);
    }

    static Instruction QuotaAdjustment(string unit, decimal perHour)
    {
        var instruction = ActiveAdjustment(guard: null);
        instruction.Adjustment!.Quota = new AdjustmentQuota
        {
            Amount = 10m,
            Unit = unit,
            EveryDays = 7,
            PerHour = perHour,
            MeterSensorId = unit == QuotaUnits.Kwh ? "sensor.charger_energy" : null
        };
        return instruction;
    }

    // The period is the week that ends at local midnight on Friday 13 November.
    static QuotaStatus Status(decimal done, decimal left, decimal hoursNeeded, decimal hoursLeft)
    {
        var period = new QuotaPeriod(PlannerRig.Utc(5, 23), PlannerRig.Utc(12, 23));
        return new QuotaStatus(period, done, left, hoursNeeded, hoursLeft, Reached: false, MustRunNow: false);
    }

    static Dictionary<string, QuotaStatus> Counts(QuotaStatus status)
    {
        return new Dictionary<string, QuotaStatus> { ["abc12345"] = status };
    }

    static Instruction ActiveAdjustment(string? guard)
    {
        return new Instruction
        {
            Id = "abc12345",
            Text = "Keep the heat pump low when it is expensive",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = "climate.heat_pump",
                MinValue = 17,
                MaxValue = 21,
                GuardSensorIds = guard is null ? [] : [guard],
                GuardBelow = guard is null ? null : 19m,
                Intent = "Save money"
            }
        };
    }

    static PriceList Prices(params PriceSlot[] slots)
    {
        return new PriceList(slots.OrderBy(slot => slot.StartUtc).ToList(), "SEK/kWh");
    }

    static PriceSlot Slot(DateTimeOffset startUtc, decimal price)
    {
        return new PriceSlot(startUtc, startUtc.AddMinutes(15), price);
    }

    // One slot per hour, from the start.
    static PriceSlot[] Hours(DateTimeOffset startUtc, int count, decimal price)
    {
        return Enumerable.Range(0, count)
            .Select(hour => new PriceSlot(startUtc.AddHours(hour), startUtc.AddHours(hour + 1), price))
            .ToArray();
    }

    static Dictionary<string, HomeDevice> Devices(params HomeDevice[] devices)
    {
        return devices.ToDictionary(device => device.EntityId);
    }

    static HomeDevice Sensor(string entityId, string name, string deviceClass, string state)
    {
        return new HomeDevice
        {
            EntityId = entityId,
            Name = name,
            Domain = "sensor",
            DeviceClass = deviceClass,
            State = state
        };
    }

    static HomeDevice Climate(string entityId, string name, decimal current, decimal target)
    {
        return new HomeDevice
        {
            EntityId = entityId,
            Name = name,
            Domain = "climate",
            State = "heat",
            CurrentTemperature = current,
            TargetTemperature = target
        };
    }
}
