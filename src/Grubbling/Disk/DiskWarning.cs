using System.Globalization;

namespace Grubbling.Disk;

// Says when the disk is filling up, from the daily readings. A full disk stops Home Assistant from saving its history, its
// backups and its updates, so the user must hear about it while there is still room. Pure.
public static class DiskWarning
{
    public const double FullPercent = 90;

    // A rise this big in a day is not normal growth. It is most often a backup.
    public const double RisePercent = 5;

    // Under this there is plenty of room, so even a big rise is no reason to disturb anyone.
    public const double RiseMattersAbovePercent = 75;

    // A disk that stays full is told about again after this many days, not every day.
    public const int RemindAfterDays = 7;

    const string Advice = "Old backups are a common cause. See Settings → System → Backups in Home Assistant, and the Storage tab here.";

    // The warning for today's reading, or null when there is nothing to say. earlier holds the readings of the days before.
    public static string? For(StorageReading today, List<StorageReading> earlier)
    {
        if (today is not { UsedPercent: { } used, FreeGb: { } free })
        {
            return null;
        }

        // Rounded like the readings, so a rise of exactly 5 points is not 4.9999.
        var before = earlier.FirstOrDefault(reading => reading.Date == today.Date.AddDays(-1));
        if (used >= RiseMattersAbovePercent && before?.UsedPercent is { } yesterday && Math.Round(used - yesterday, 1) >= RisePercent)
        {
            return $"The disk went from {Text(yesterday)}% to {Text(used)}% full in a day, with {Text(free)} GB free. {Advice}";
        }

        var toldLately = earlier.Any(reading => reading.Warned && reading.Date > today.Date.AddDays(-RemindAfterDays));
        if (used >= FullPercent && !toldLately)
        {
            return $"The disk is {Text(used)}% full, with {Text(free)} GB free. {Advice}";
        }

        return null;
    }

    static string Text(double value)
    {
        return value.ToString("0.#", CultureInfo.InvariantCulture);
    }
}
