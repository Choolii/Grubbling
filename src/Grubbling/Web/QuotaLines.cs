using Grubbling.DayPlans;
using Grubbling.Rules;

namespace Grubbling.Web;

// One line per active quota on where its period stands, for the instruction's card on the Instructions page.
public static class QuotaLines
{
    public static async Task<List<AdjustmentStateView>> ReadAsync(
        InstructionStore instructions,
        QuotaStore quotas,
        TimeZoneInfo zone,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var active = (await instructions.ListAsync(ct))
            .Where(instruction => instruction.Status == InstructionStatus.Active && instruction.Adjustment?.Quota is not null)
            .ToList();

        var statuses = await QuotaStatusReader.ReadAsync(quotas, active, zone, nowUtc, ct);
        return active
            .Select(instruction => new AdjustmentStateView(
                instruction.Id,
                QuotaWords.Progress(statuses[instruction.Id], instruction.Adjustment!.Quota!, zone)))
            .ToList();
    }
}
