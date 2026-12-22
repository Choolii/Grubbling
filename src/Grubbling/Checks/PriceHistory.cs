using Grubbling.Planner;
using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Checks;

// The prices of the last few days, kept in price-history-v2.json. The price sensor lists only today and tomorrow, so a
// deadline checked after midnight would have lost the prices of its own window, which starts the day before.
// Every planner pass merges in what the sensor shows. Only a change is written, because each write wears the SD card.
//
// The unit is kept with the prices. When the user picks a sensor in another unit (SEK/kWh to €/kWh), the old prices
// are dropped, because an average over both would be a number in no currency at all.
// The first version of this file kept no unit, so it had another name. That file is simply not read any more: it held
// three days at most, and losing them costs only a few checks without prices.
public sealed class PriceHistory(GrubblingSettings settings, TimeProvider timeProvider)
{
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(3);

    const string FileName = "price-history-v2.json";

    readonly JsonFile<PriceHistoryData> file = new(Path.Combine(settings.DataDirectory, FileName));

    // Passes do not overlap, but a read-merge-write must not interleave with another one, so it holds this gate.
    readonly SemaphoreSlim gate = new(1, 1);

    // Returns true when the file was written. Most passes change nothing, so most passes write nothing.
    public async Task<bool> MergeAsync(List<PriceSlot> incoming, string? unit, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var stored = await file.LoadAsync(ct);
            var kept = stored.Unit == unit ? stored.Slots : [];

            var merged = Merge(kept, incoming, timeProvider.GetUtcNow());
            if (stored.Unit == unit && merged.SequenceEqual(stored.Slots))
            {
                return false;
            }

            await file.SaveAsync(new PriceHistoryData { Unit = unit, Slots = merged }, ct);
            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    // The kept prices, but only when they are in this unit. Prices in another unit are not there for the caller.
    public async Task<List<PriceSlot>> ListAsync(string? unit, CancellationToken ct = default)
    {
        var stored = await file.LoadAsync(ct);
        return stored.Unit == unit ? stored.Slots : [];
    }

    // Keyed by start time, so a slot is never kept twice. A slot that came in again replaces the stored one.
    // Slots that started before the cut are dropped. The result is sorted by start. Pure.
    public static List<PriceSlot> Merge(List<PriceSlot> stored, List<PriceSlot> incoming, DateTimeOffset nowUtc)
    {
        var byStart = new Dictionary<DateTimeOffset, PriceSlot>();
        foreach (var slot in stored)
        {
            byStart[slot.StartUtc] = slot;
        }

        foreach (var slot in incoming)
        {
            byStart[slot.StartUtc] = slot;
        }

        var oldest = Cut(nowUtc);
        return byStart.Values
            .Where(slot => slot.StartUtc >= oldest)
            .OrderBy(slot => slot.StartUtc)
            .ToList();
    }

    // The oldest slot kept is the UTC midnight KeepFor ago. A cut at the exact time would move every quarter hour, so a
    // slot would drop off every quarter hour and the file would be rewritten that often. A midnight cut moves once a day.
    static DateTimeOffset Cut(DateTimeOffset nowUtc)
    {
        return new DateTimeOffset((nowUtc - KeepFor).UtcDateTime.Date, TimeSpan.Zero);
    }
}

// The whole content of price-history-v2.json.
public sealed class PriceHistoryData
{
    // The unit the prices are in, such as SEK/kWh. Null when the sensor gives none.
    public string? Unit { get; set; }

    public List<PriceSlot> Slots { get; set; } = [];
}
