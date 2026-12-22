namespace Grubbling.Weather;

// The last outdoor forecast that was read, kept in memory. A forecast changes every few hours, so a good read is kept for
// thirty minutes. A failed read (null) is kept for ten, so a Home Assistant that has no weather entity is asked again
// soon, but not on every planner pass. A singleton: it is the one place this state lives.
public sealed class WeatherForecastCache
{
    static readonly TimeSpan KeepRead = TimeSpan.FromMinutes(30);

    static readonly TimeSpan KeepFailure = TimeSpan.FromMinutes(10);

    readonly Lock gate = new();

    DateTimeOffset readAtUtc;
    OutdoorForecast? forecast;

    // The forecast while it is fresh. Fresh is true for a kept failure too, with a null forecast.
    public (bool Fresh, OutdoorForecast? Forecast) Get(DateTimeOffset nowUtc)
    {
        lock (gate)
        {
            var keep = forecast is null ? KeepFailure : KeepRead;
            if (nowUtc - readAtUtc >= keep)
            {
                return (false, null);
            }

            return (true, forecast);
        }
    }

    // Null means the read failed.
    public void Put(DateTimeOffset nowUtc, OutdoorForecast? read)
    {
        lock (gate)
        {
            readAtUtc = nowUtc;
            forecast = read;
        }
    }
}
