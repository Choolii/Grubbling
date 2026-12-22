using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Rules;

namespace Grubbling.Outlook;

// Looks at the coming days when a look is due (see DaysAheadDue). The planner calls it on every pass, just before the day
// plan, so a new look is in the plan made on the same pass. It does nothing while no adjustment runs, nothing without
// prices, and nothing without a forecast after them. Transient: it holds the AI call.
public sealed class DaysAheadRunner(
    DaysAheadStore store,
    DaysAheadMaker maker,
    InstructionStore instructions,
    QuotaStore quotas,
    PriceForecasts forecasts,
    ActionLog log,
    TimeProvider timeProvider)
{
    public async Task RunDueAsync(TimeZoneInfo zone, PriceList? prices, CancellationToken ct)
    {
        if (prices is null || prices.Slots.Count == 0)
        {
            return;
        }

        var active = await ActiveAdjustmentsAsync(ct);
        if (active.Count == 0)
        {
            return;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var today = PriceTime.DateOf(nowUtc, zone);
        var lastPriceDay = DaysAheadBuilder.LastPriceDay(DayPlanPrices.Days(prices, zone, today), today);
        var last = await store.LoadAsync(ct);
        var trigger = DaysAheadDue.Reason(last, today, lastPriceDay, nowUtc);
        if (trigger is null)
        {
            return;
        }

        var forecast = await forecasts.ReadAsync(zone, ct);
        var counts = await QuotaStatusReader.ReadAsync(quotas, active, zone, nowUtc, ct);
        var request = forecast is null ? null : DaysAheadBuilder.Build(nowUtc, zone, prices, forecast, active, last, counts);
        if (request is null)
        {
            return;
        }

        var answer = await maker.WriteAsync(request.Input, request.Span, ct);
        var made = new DaysAhead(
            Day: today,
            MadeAtUtc: nowUtc,
            Trigger: trigger,
            Summary: answer.Read?.Summary ?? answer.Failure,
            Days: answer.Read?.Days ?? [],
            FromAi: answer.Read is not null,
            ModelName: answer.ModelName,
            LastPriceDay: lastPriceDay);

        await store.SaveAsync(made, ct);
        await log.AddAsync(LogEntryOf(made), ct);
    }

    async Task<List<Instruction>> ActiveAdjustmentsAsync(CancellationToken ct)
    {
        var all = await instructions.ListAsync(ct);
        return ActiveAdjustments.Of(all);
    }

    static LogEntry LogEntryOf(DaysAhead made)
    {
        return new LogEntry
        {
            TimeUtc = made.MadeAtUtc,
            Kind = LogKinds.DaysAhead,
            Message = made.Summary,
            Details = made.Days.Select(day => new LogDetail(DaysAheadText.DayName(day.Date), DaysAheadText.Line(day))).ToList()
        };
    }
}
