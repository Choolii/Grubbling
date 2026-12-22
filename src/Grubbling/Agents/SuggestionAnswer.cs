namespace Grubbling.Agents;

// The answer both suggest tools give once the suggestion is stored. One place, so the two tools read the same.
public static class SuggestionAnswer
{
    public const int MaxReasonLength = 200;

    public static async Task<string> SaveAsync(AgentSuggestionStore suggestions, AgentSuggestion suggestion, CancellationToken ct)
    {
        var result = await suggestions.AddAsync(suggestion, ct);

        if (result == SuggestionAdd.AlreadySuggested)
        {
            return AgentAnswer.Json(new { ok = true, alreadySuggested = true });
        }

        if (result == SuggestionAdd.TooMany)
        {
            return AgentAnswer.Error(
                $"The agent already has {AgentSuggestionStore.MaxOpenPerAgent} open suggestions. Wait until the user has answered them.");
        }

        return AgentAnswer.Json(new { ok = true, suggestionId = suggestion.Id });
    }
}
