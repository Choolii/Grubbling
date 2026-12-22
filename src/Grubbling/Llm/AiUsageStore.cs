using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Llm;

// How much the AI was used: one row per day, use, model and agent, with the calls and the tokens. Stored in ai-usage.json.
// Days are UTC days, so the file does not depend on the home's zone. Rows older than KeepDays are dropped.
// A singleton: every AI call adds to it.
public sealed class AiUsageStore(GrubblingSettings settings, TimeProvider timeProvider)
{
    public const int KeepDays = 400;

    readonly JsonFile<List<AiUsageDay>> file = new(Path.Combine(settings.DataDirectory, "ai-usage.json"));

    // Counts one call. Tokens are null when the provider did not count them, or when the call failed.
    public Task AddAsync(ResolvedModel model, bool failed, TokenUsage? tokens, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        return file.ChangeAsync(days => Add(days, today, model, failed, tokens), ct);
    }

    public Task<List<AiUsageDay>> LoadAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    static void Add(List<AiUsageDay> days, DateOnly today, ResolvedModel model, bool failed, TokenUsage? tokens)
    {
        days.RemoveAll(day => day.Day < today.AddDays(-KeepDays));

        var row = days.FirstOrDefault(day =>
            day.Day == today && day.Use == model.Use && day.ModelId == model.Id && day.AgentId == model.AgentId);
        if (row is null)
        {
            row = new AiUsageDay { Day = today, Use = model.Use, ModelId = model.Id, ModelName = model.Model, AgentId = model.AgentId };
            days.Add(row);
        }

        // A renamed agent shows its new name from now on.
        row.AgentName = model.AgentName;

        row.Calls++;
        if (failed)
        {
            row.Failed++;
        }

        row.PromptTokens += tokens?.PromptTokens ?? 0;
        row.CompletionTokens += tokens?.CompletionTokens ?? 0;
    }
}

// The AI calls of one day, for one use and one model. ModelName is kept so a deleted model still has a name.
public sealed class AiUsageDay
{
    public DateOnly Day { get; set; }

    public string Use { get; set; } = AiUses.Other;

    public string ModelId { get; set; } = string.Empty;

    public string ModelName { get; set; } = string.Empty;

    // Set only for an agent's calls. The name is the agent's name when it last called.
    public string? AgentId { get; set; }

    public string? AgentName { get; set; }

    public int Calls { get; set; }

    public int Failed { get; set; }

    public long PromptTokens { get; set; }

    public long CompletionTokens { get; set; }
}
