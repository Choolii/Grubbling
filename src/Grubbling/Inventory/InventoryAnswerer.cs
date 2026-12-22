using Grubbling.Llm;

namespace Grubbling.Inventory;

// Answers the questions of the last run. The AI reads the answer with the home and the last result, and gives a new result.
// The groups the user approved stay as they are: code keeps them, the AI does not decide that.
public sealed class InventoryAnswerer(
    InventoryGate gate,
    InventoryStore store,
    ProviderStore providers,
    InventoryWriter writer,
    TimeProvider timeProvider)
{
    public async Task AnswerAsync(string text, CancellationToken ct)
    {
        if (!gate.TryBegin())
        {
            throw new InventoryStateException("The inventory is busy. Wait for the run to finish.");
        }

        try
        {
            await AnswerOnceAsync(text, ct);
        }
        finally
        {
            gate.End();
        }
    }

    async Task AnswerOnceAsync(string text, CancellationToken ct)
    {
        var run = await store.LoadAsync(ct);
        if (run is null || run.Status != InventoryStatus.Done || run.Facts is null)
        {
            throw new InventoryStateException("Run the inventory first. Answers are read from its result.");
        }

        var model = await providers.GetForJobAsync(AiJob.Inventory, ct) ?? throw new NoAiProviderException();
        var facts = run.Facts;
        var sent = FactsToSend(run, facts);
        var outages = facts.Outages ?? [];
        var input = new AnswerInput(sent, facts.Notes, outages.Select(outage => outage.Text).ToList(), run.Groups.Where(IsPending).ToList(), run.Concerns, run.Questions, text);
        var answer = await writer.WriteAsync(model, input, IdsOf(sent), ct);
        var result = answer.Result ?? throw new InventoryAiException(answer.Problem);

        var answered = timeProvider.GetUtcNow();

        await store.ChangeAsync(saved =>
        {
            // The user may have approved or dismissed a group while the AI was thinking, so the groups are read again here.
            // Decided groups stay as they are and the AI's new groups come after them.
            var decided = saved.Groups.Where(group => !IsPending(group)).ToList();
            var fresh = InventoryGroupMaker.Make(InventoryMerge.WithoutApproved(decided, result.Groups), facts);

            saved.Groups = decided.Concat(fresh).ToList();
            saved.Concerns = OutageFinder.WithoutOutageConcerns(result.Concerns, outages);
            saved.Questions = result.Questions;
            saved.Answers.Add(new InventoryAnswer(text, answered));
            saved.Model = InventoryModelName.Of(model);
        }, ct);
    }

    static bool IsPending(InventoryGroup group)
    {
        return !group.Approved && !group.Dismissed;
    }

    // A big home must not be sent whole for every answer. The AI gets the devices of the groups still open and of the
    // questions, which is what the answer can change, and never more than one call of a run holds.
    static List<FactGroup> FactsToSend(InventoryRun run, InventoryFacts facts)
    {
        var wanted = run.Groups
            .Where(IsPending)
            .SelectMany(group => group.Entities.Select(entity => entity.EntityId))
            .Concat(run.Questions.SelectMany(question => question.EntityIds))
            .ToHashSet();

        return facts.Groups
            .Where(group => group.Entities.Any(entity => wanted.Contains(entity.EntityId)))
            .Take(InventoryBatches.MaxGroupsPerCall)
            .ToList();
    }

    static HashSet<string> IdsOf(List<FactGroup> groups)
    {
        return groups
            .SelectMany(group => group.Entities)
            .Select(entity => entity.EntityId)
            .ToHashSet();
    }
}
