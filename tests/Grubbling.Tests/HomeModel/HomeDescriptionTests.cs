using System.Globalization;
using Grubbling.HomeModel;
using Xunit;

namespace Grubbling.Tests.HomeModel;

public sealed class HomeDescriptionTests
{
    const string Header = "Home layout. Devices marked PROTECTED must never be changed.\n";

    [Fact]
    public void Describe_StartsWithHeaderLine()
    {
        var text = HomeDescription.Describe(BuildSnapshot());

        Assert.StartsWith(Header, text);
    }

    [Fact]
    public void Describe_ListsRoomsDevicesProtectionAndNotes()
    {
        var snapshot = BuildSnapshot();

        var text = HomeDescription.Describe(snapshot);

        Assert.Contains("Room: Bathroom\n", text);
        Assert.Contains("- switch.floor_heat \"Floor heating\" (on) — can shift, 1.5 kW. Nicknames: floor heat\n", text);
        Assert.Contains("Room: Garage\n", text);
        Assert.Contains("- lock.garage \"Garage lock\" (locked) — PROTECTED, never change\n", text);
        Assert.Contains("Not in a room:\n", text);
        Assert.Contains("- sensor.nordpool_kwh_se3 \"Electricity price\" (1.23 SEK/kWh)\n", text);
        Assert.Contains("Price sensor: sensor.nordpool_kwh_se3\n", text);
        Assert.Contains("Notes:\n- The bathroom floor takes 2 hours to warm up. (switch.floor_heat)\n", text);
    }

    [Fact]
    public void Describe_SaysNoDevicesFound_WhenHomeIsEmpty()
    {
        var snapshot = new HomeSnapshot();

        var text = HomeDescription.Describe(snapshot);

        Assert.Equal(Header + "No devices found.\n", text);
    }

    [Fact]
    public void Describe_ListsEveryNicknameAndTheProfileNote()
    {
        var device = new HomeDevice
        {
            EntityId = "water_heater.main",
            Name = "Water heater",
            Domain = "water_heater",
            State = "heat",
            Room = "Utility",
            Profile = new DeviceProfile
            {
                EntityId = "water_heater.main",
                Nicknames = ["hot water", "the tank"],
                Notes = "Heats slowly after a shower."
            }
        };
        var snapshot = new HomeSnapshot { Rooms = [new HomeRoom { Name = "Utility", Devices = [device] }] };

        var text = HomeDescription.Describe(snapshot);

        Assert.Contains("Nicknames: hot water, the tank. Note: Heats slowly after a shower.\n", text);
    }

    [Fact]
    public void Describe_FormatsPowerWithDotEvenWhenLocaleUsesComma()
    {
        // Some locales write 1.5 as "1,5". The prompt must not depend on the machine's locale.
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var text = HomeDescription.Describe(BuildSnapshot());

            Assert.Contains("can shift, 1.5 kW.", text);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Describe_KeepsEachDeviceOnOneLine_WhenNameHasLineBreak()
    {
        var device = new HomeDevice
        {
            EntityId = "switch.odd",
            Name = "Floor\nheating",
            Domain = "switch",
            State = "on",
            Room = "Bathroom"
        };
        var snapshot = new HomeSnapshot { Rooms = [new HomeRoom { Name = "Bathroom", Devices = [device] }] };

        var text = HomeDescription.Describe(snapshot);

        Assert.Contains("- switch.odd \"Floor heating\" (on)\n", text);
    }

    [Fact]
    public void Describe_ListsClimateTargetCurrentTemperatureAndRange()
    {
        var heatPump = ClimateDevice(target: 21m, current: 21.5m, min: 16m, max: 30m);
        var snapshot = new HomeSnapshot { Unassigned = [heatPump] };

        var text = HomeDescription.Describe(snapshot);

        Assert.Contains("- climate.luftvarmepump \"Luftvärmepump\" (heat) — set to 21 °C, now 21.5 °C, allowed 16–30 °C\n", text);
    }

    [Fact]
    public void Describe_SkipsTemperatureFacts_WhichTheDeviceDoesNotReport()
    {
        var heater = ClimateDevice(target: 55m, current: null, min: null, max: null) with
        {
            EntityId = "water_heater.main",
            Name = "Water heater",
            Domain = "water_heater"
        };
        var plain = ClimateDevice(target: null, current: null, min: null, max: null) with
        {
            EntityId = "climate.plain",
            Name = "Plain"
        };
        var snapshot = new HomeSnapshot { Unassigned = [heater, plain] };

        var text = HomeDescription.Describe(snapshot);

        Assert.Contains("- water_heater.main \"Water heater\" (heat) — set to 55 °C\n", text);
        Assert.Contains("- climate.plain \"Plain\" (heat)\n", text);
    }

    [Fact]
    public void Describe_FormatsTemperaturesWithDotEvenWhenLocaleUsesComma()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var snapshot = new HomeSnapshot { Unassigned = [ClimateDevice(target: 21m, current: 21.5m, min: 16m, max: 30m)] };

            var text = HomeDescription.Describe(snapshot);

            Assert.Contains("now 21.5 °C", text);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    static HomeDevice ClimateDevice(decimal? target, decimal? current, decimal? min, decimal? max)
    {
        return new HomeDevice
        {
            EntityId = "climate.luftvarmepump",
            Name = "Luftvärmepump",
            Domain = "climate",
            State = "heat",
            TargetTemperature = target,
            CurrentTemperature = current,
            MinTemperature = min,
            MaxTemperature = max
        };
    }

    static HomeSnapshot BuildSnapshot()
    {
        var floorHeat = new HomeDevice
        {
            EntityId = "switch.floor_heat",
            Name = "Floor heating",
            Domain = "switch",
            State = "on",
            Room = "Bathroom",
            Profile = new DeviceProfile
            {
                EntityId = "switch.floor_heat",
                Nicknames = ["floor heat"],
                CanShift = true,
                PowerKw = 1.5m
            }
        };

        var garageLock = new HomeDevice
        {
            EntityId = "lock.garage",
            Name = "Garage lock",
            Domain = "lock",
            State = "locked",
            Room = "Garage",
            IsProtected = true
        };

        var price = new HomeDevice
        {
            EntityId = "sensor.nordpool_kwh_se3",
            Name = "Electricity price",
            Domain = "sensor",
            State = "1.23",
            Unit = "SEK/kWh"
        };

        return new HomeSnapshot
        {
            Rooms =
            [
                new HomeRoom { Name = "Bathroom", Devices = [floorHeat] },
                new HomeRoom { Name = "Garage", Devices = [garageLock] }
            ],
            Unassigned = [price],
            PriceSensorEntityId = "sensor.nordpool_kwh_se3",
            Notes =
            [
                new MemoryNote
                {
                    Id = "abc12345",
                    Text = "The bathroom floor takes 2 hours to warm up.",
                    EntityId = "switch.floor_heat"
                }
            ]
        };
    }
}
