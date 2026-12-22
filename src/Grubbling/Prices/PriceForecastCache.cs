namespace Grubbling.Prices;

// The last forecast that was read, kept in memory. A forecast changes a few times a day, and the planner runs every few
// minutes, so it is read at most once an hour. A failed read is kept too, so a service that is down is asked again
// after fifteen minutes, not on every pass. A singleton: it is the one place this state lives.
public sealed class PriceForecastCache
{
    static readonly TimeSpan KeepRead = TimeSpan.FromHours(1);

    static readonly TimeSpan KeepFailure = TimeSpan.FromMinutes(15);

    readonly Lock gate = new();

    string? address;
    DateTimeOffset readAtUtc;
    List<ForecastPoint>? points;

    // The points for this address while they are fresh. Fresh is true for a kept failure too, with null points.
    public (bool Fresh, List<ForecastPoint>? Points) Get(string forAddress, DateTimeOffset nowUtc)
    {
        lock (gate)
        {
            if (address != forAddress)
            {
                return (false, null);
            }

            var keep = points is null ? KeepFailure : KeepRead;
            if (nowUtc - readAtUtc >= keep)
            {
                return (false, null);
            }

            return (true, points);
        }
    }

    // Null points means the read failed.
    public void Put(string forAddress, DateTimeOffset nowUtc, List<ForecastPoint>? read)
    {
        lock (gate)
        {
            address = forAddress;
            readAtUtc = nowUtc;
            points = read;
        }
    }
}
