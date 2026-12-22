using Grubbling.HomeModel;
using Grubbling.Llm;

namespace Grubbling.Inventory;

// Makes one inventory run: reads the home, asks the AI about each batch of groups, and keeps the groups for the user to
// approve. Each step is saved, so the page can show how far the run is. A run that fails is saved as failed, with the reason.
// Transient: it holds the AI writer, which holds the typed HTTP client.
public sealed class InventoryRunner(
    InventoryCollector collector,
    InventoryWriter writer,
    InventoryStore store,
    HomeClock clock,
    TimeProvider timeProvider,
    ILogger<InventoryRunner> logger)
{
    public async Task RunAsync(ResolvedModel model, CancellationToken ct)
    {
        try
        {
            await RunStepsAsync(model, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "The inventory run stopped with an error.");
            await FailAsync(ex.Message, ct);
        }
    }

    async Task RunStepsAsync(ResolvedModel model, CancellationToken ct)
    {
        var zone = await clock.TryZoneAsync(ct) ?? TimeZoneInfo.Utc;
        var facts = await collector.CollectAsync(zone, entities => SetLookingAsync(entities, ct), ct);
        var batches = InventoryBatches.Split(facts.Groups);

        await store.ChangeAsync(run => run.Facts = facts, ct);

        var outageTexts = facts.Outages.Select(outage => outage.Text).ToList();
        var results = new List<InventoryResult>();
        for (var index = 0; index < batches.Count; index++)
        {
            await SetAskingAsync(index + 1, batches.Count, ct);

            var batch = batches[index];
            var answer = await writer.WriteAsync(model, new RunInput(batch, facts.Notes, outageTexts), IdsOf(batch), ct);
            if (answer.Result is null)
            {
                await FailAsync(answer.Problem, ct);
                return;
            }

            // Dropped per call, so concerns about an outage do not use up the places of the real ones.
            var concerns = OutageFinder.WithoutOutageConcerns(answer.Result.Concerns, facts.Outages);
            results.Add(answer.Result with { Concerns = concerns });
        }

        await FinishAsync(facts, InventoryMerge.Merge(results), ct);
    }

    async Task SetLookingAsync(int entities, CancellationToken ct)
    {
        await store.ChangeAsync(run => run.Progress = new InventoryProgress
        {
            Stage = InventoryStage.Looking,
            Entities = entities
        }, ct);
    }

    async Task SetAskingAsync(int call, int calls, CancellationToken ct)
    {
        await store.ChangeAsync(run => run.Progress = new InventoryProgress
        {
            Stage = InventoryStage.Asking,
            Entities = run.Facts?.EntityCount ?? 0,
            Call = call,
            Calls = calls
        }, ct);
    }

    async Task FinishAsync(InventoryFacts facts, InventoryResult merged, CancellationToken ct)
    {
        var groups = InventoryGroupMaker.Make(merged.Groups, facts);
        var finished = timeProvider.GetUtcNow();

        await store.ChangeAsync(run =>
        {
            run.Status = InventoryStatus.Done;
            run.FinishedUtc = finished;
            run.Progress = null;
            run.Groups = groups;
            run.Concerns = merged.Concerns;
            run.Questions = merged.Questions;
        }, ct);
    }

    async Task FailAsync(string problem, CancellationToken ct)
    {
        var finished = timeProvider.GetUtcNow();

        await store.ChangeAsync(run =>
        {
            run.Status = InventoryStatus.Failed;
            run.Problem = problem;
            run.FinishedUtc = finished;
            run.Progress = null;
        }, ct);
    }

    static HashSet<string> IdsOf(List<FactGroup> groups)
    {
        return groups
            .SelectMany(group => group.Entities)
            .Select(entity => entity.EntityId)
            .ToHashSet();
    }
}
