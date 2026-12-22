namespace Grubbling.Weather;

// One hour of the outdoor forecast: when it starts, and the temperature in °C.
public sealed record ForecastHour(DateTimeOffset TimeUtc, decimal Temperature);

// The hourly outdoor forecast from one Home Assistant weather entity, in time order.
public sealed record OutdoorForecast(string EntityId, List<ForecastHour> Hours);
