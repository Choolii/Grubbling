using Grubbling.HomeAssistant;

namespace Grubbling.HomeModel;

// Knows what "now" is in the home's time zone. Rule times are local Home Assistant time, so the AI needs this.
public sealed class HomeClock(
    HomeAssistantClient homeAssistant,
    TimeProvider timeProvider,
    ZoneMemory memory,
    ILogger<HomeClock> logger)
{
    // The zone almost never changes, so it is read once an hour instead of on every tick. Every tick used to ask Home Assistant.
    static readonly TimeSpan ZoneLifetime = TimeSpan.FromHours(1);

    // The AI's clock and the messages use this. Before any zone has been read, the clock is UTC, and the warning says so.
    public async Task<DateTimeOffset> LocalNowAsync(CancellationToken ct = default)
    {
        var zone = await CurrentZoneAsync(ct) ?? TimeZoneInfo.Utc;
        return TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone);
    }

    // Shows any moment in the home's zone, such as the time an override ends.
    public async Task<DateTimeOffset> ToLocalAsync(DateTimeOffset utcTime, CancellationToken ct = default)
    {
        var zone = await CurrentZoneAsync(ct) ?? TimeZoneInfo.Utc;
        return TimeZoneInfo.ConvertTime(utcTime, zone);
    }

    // The home's zone, or null until one has been read. The planner must not guess it: a UTC guess would move every
    // deadline by hours.
    public Task<TimeZoneInfo?> TryZoneAsync(CancellationToken ct = default)
    {
        return CurrentZoneAsync(ct);
    }

    // The zone already read, without asking Home Assistant. For the pages that are read every few seconds. The planner
    // reads the zone on every pass, so it is known soon after a start. Null until then, and then the caller reads it.
    public TimeZoneInfo? KnownZone()
    {
        return memory.Zone;
    }

    // Null until a zone has been read at least once. The executor uses this: a rule must never fire on a guessed clock,
    // because a UTC guess would fire every rule hours early or late.
    public async Task<DateTimeOffset?> TryLocalNowAsync(CancellationToken ct = default)
    {
        var zone = await CurrentZoneAsync(ct);
        if (zone is null)
        {
            return null;
        }

        return TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone);
    }

    // Returns the remembered zone when it is fresh. Otherwise it reads Home Assistant again. A failed read keeps the
    // last good zone, so a short Home Assistant outage does not change the clock. Null only when no read ever worked.
    async Task<TimeZoneInfo?> CurrentZoneAsync(CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow();
        if (memory.Zone is not null && nowUtc - memory.ReadUtc < ZoneLifetime)
        {
            return memory.Zone;
        }

        try
        {
            var id = await homeAssistant.GetTimeZoneAsync(ct);
            var zone = FindZone(id);
            memory.Remember(zone, nowUtc);
            return zone;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the time zone from Home Assistant. Keeping the last known zone.");
            return memory.Zone;
        }
    }

    // IANA ids such as Europe/Stockholm work with FindSystemTimeZoneById on .NET, on Windows and Linux.
    static TimeZoneInfo FindZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new InvalidOperationException("Home Assistant sent no time zone.");
        }

        return TimeZoneInfo.FindSystemTimeZoneById(id);
    }
}
