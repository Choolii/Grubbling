namespace Grubbling.Solar;

// What the solar panels are expected to make in one hour. The kWh of an hour is also its average power in kW.
public sealed record SolarHour(DateTimeOffset StartUtc, decimal Kwh);
