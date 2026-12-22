using Grubbling.Rules;

namespace Grubbling.DayPlans;

// Reads where each quota stands now: what is done in the period that runs, from quotas.json. Keyed by instruction id, so
// the day plan and the look at the coming days read the same counts. An adjustment without a quota has no entry.
public static class QuotaStatusReader
{
    public static async Task<Dictionary<string, QuotaStatus>> ReadAsync(
        QuotaStore store,
        List<Instruction> active,
        TimeZoneInfo zone,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        var statuses = new Dictionary<string, QuotaStatus>();
        var withQuota = active.Where(instruction => instruction.Adjustment?.Quota is not null).ToList();
        if (withQuota.Count == 0)
        {
            return statuses;
        }

        var records = await store.ListAsync(ct);
        foreach (var instruction in withQuota)
        {
            statuses[instruction.Id] = StatusOf(instruction, records, zone, nowUtc);
        }

        return statuses;
    }

    static QuotaStatus StatusOf(Instruction instruction, List<QuotaRecord> records, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        var quota = instruction.Adjustment!.Quota!;
        var period = QuotaProgress.PeriodOf(nowUtc, zone, quota.EveryDays);
        var record = records.FirstOrDefault(item => item.InstructionId == instruction.Id);
        return QuotaProgress.StatusOf(quota, period, record, nowUtc);
    }
}
