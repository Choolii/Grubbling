using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Economy;

// The energy of each device with an energy sensor and an active adjustment, one row per device and day, in energy-days.json.
// LastDay is the newest day written, so each day is written once. Rows older than KeepDays are dropped.
public sealed class EnergyDayStore(GrubblingSettings settings)
{
    public const int KeepDays = 400;

    readonly JsonFile<EnergyDayFile> file = new(Path.Combine(settings.DataDirectory, "energy-days.json"));

    public async Task<DateOnly?> LastDayAsync(CancellationToken ct = default)
    {
        return (await file.LoadAsync(ct)).LastDay;
    }

    public async Task<List<EnergyDay>> ListAsync(CancellationToken ct = default)
    {
        return (await file.LoadAsync(ct)).Days;
    }

    // Writes one day's rows, which may be none, and marks the day done.
    public Task SaveDayAsync(DateOnly day, List<EnergyDay> rows, CancellationToken ct = default)
    {
        return file.ChangeAsync(data =>
        {
            data.Days.RemoveAll(row => row.Day == day || row.Day < day.AddDays(-KeepDays));
            data.Days.AddRange(rows);
            data.LastDay = day;
        }, ct);
    }
}

public sealed class EnergyDayFile
{
    public DateOnly? LastDay { get; set; }

    public List<EnergyDay> Days { get; set; } = [];
}

// One device's energy over one day of the home's zone. Cost and AverageCost are null when that day's prices had gaps.
// Estimated is true when the kWh come from the time the switch was on and its power, not from an energy sensor. SensorId
// is then the switch itself.
public sealed record EnergyDay(
    DateOnly Day,
    string InstructionId,
    string EntityId,
    string SensorId,
    decimal Kwh,
    decimal? Cost,
    decimal? AverageCost,
    string? Unit,
    bool Estimated = false);
