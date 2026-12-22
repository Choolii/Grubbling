using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Agents;

// Keeps the agents' suggestions in agent-suggestions.json. Register it as a singleton: the JsonFile inside holds the lock for that file.
public sealed class AgentSuggestionStore(GrubblingSettings settings, TimeProvider timeProvider)
{
    const string FileName = "agent-suggestions.json";

    // The most open suggestions one agent may have. It must wait for the user to answer before it suggests more, so it does not pile them up.
    public const int MaxOpenPerAgent = 3;

    // Used and dismissed suggestions are kept this long, and dropped on the next save after that.
    public static readonly TimeSpan KeptAfterAnswer = TimeSpan.FromDays(60);

    readonly JsonFile<List<AgentSuggestion>> file = new(Path.Combine(settings.DataDirectory, FileName));

    public Task<List<AgentSuggestion>> ListAsync(CancellationToken ct = default)
    {
        return file.LoadAsync(ct);
    }

    // Null when no suggestion has the id. The caller turns that into a 404.
    public async Task<AgentSuggestion?> GetAsync(string id, CancellationToken ct = default)
    {
        var all = await file.LoadAsync(ct);
        return all.FirstOrDefault(item => item.Id == id);
    }

    // The check and the save are one write, so two runs at once cannot both pass the limit or add the same text.
    public async Task<SuggestionAdd> AddAsync(AgentSuggestion suggestion, CancellationToken ct = default)
    {
        var result = SuggestionAdd.Added;

        await file.ChangeAsync(all =>
        {
            var open = all
                .Where(item => item.AgentId == suggestion.AgentId && item.Status == AgentSuggestionStatus.Open)
                .ToList();

            if (open.Any(item => item.Text == suggestion.Text))
            {
                result = SuggestionAdd.AlreadySuggested;
                return;
            }

            if (open.Count >= MaxOpenPerAgent)
            {
                result = SuggestionAdd.TooMany;
                return;
            }

            all.Add(suggestion);
            DropOld(all);
        }, ct);

        return result;
    }

    // Answers an open suggestion. False when it is not open, or does not exist. Checking and changing are one write, so two clicks
    // at once cannot both answer it, and a note is not saved twice.
    public async Task<bool> TryAnswerAsync(string id, string status, CancellationToken ct = default)
    {
        var answered = false;

        await file.ChangeAsync(all =>
        {
            var suggestion = all.FirstOrDefault(item => item.Id == id);
            if (suggestion is null || suggestion.Status != AgentSuggestionStatus.Open)
            {
                return;
            }

            answered = true;
            suggestion.Status = status;
            suggestion.DecidedUtc = timeProvider.GetUtcNow();
            DropOld(all);
        }, ct);

        return answered;
    }

    // False when no suggestion has the id.
    public async Task<bool> SetStatusAsync(string id, string status, CancellationToken ct = default)
    {
        var found = false;

        await file.ChangeAsync(all =>
        {
            var suggestion = all.FirstOrDefault(item => item.Id == id);
            if (suggestion is null)
            {
                return;
            }

            found = true;
            suggestion.Status = status;
            suggestion.DecidedUtc = status == AgentSuggestionStatus.Open ? null : timeProvider.GetUtcNow();
            DropOld(all);
        }, ct);

        return found;
    }

    // Used and dismissed suggestions older than the limit go. An open one stays however old it is, because the user has not answered it.
    void DropOld(List<AgentSuggestion> all)
    {
        var cutoff = timeProvider.GetUtcNow() - KeptAfterAnswer;
        all.RemoveAll(item => item.Status != AgentSuggestionStatus.Open && item.CreatedUtc < cutoff);
    }
}

// What happened when a suggestion was added: it was added, the agent already had the same text open, or it has too many open.
public enum SuggestionAdd
{
    Added,

    AlreadySuggested,

    TooMany
}
