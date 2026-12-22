using System.Text.Json;
using Grubbling.HomeModel;
using Grubbling.Llm;

namespace Grubbling.Inventory;

// Reads the AI's answer for the inventory. Code checks the shape, drops the ids the AI made up, cuts the long texts and
// checks the suggestions, so the AI's words are never shown unchecked. Pure.
public static class InventoryReader
{
    public const int MaxGroups = 100;

    public const int MaxConcerns = 20;

    public const int MaxQuestions = 5;

    public const int MaxTitleLength = 80;

    public const int MaxTextLength = 300;

    public const int MaxRoomLength = 60;

    public const int MaxNicknames = 5;

    public const int MaxNicknameLength = 40;

    // A draw above this is a typo or a whole house, not one device.
    public const decimal MaxPowerKw = 50m;

    static readonly JsonSerializerOptions ReplyOptions = new(JsonSerializerDefaults.Web);

    // Returns the result, or null with the reason in problem. The reason goes back to the AI in the retry.
    public static InventoryResult? Read(string reply, IReadOnlySet<string> knownIds, out string problem)
    {
        var text = ReplyCleaner.Clean(reply);
        if (text.Length == 0)
        {
            problem = "the reply is empty";
            return null;
        }

        var answer = TryParse(text, out problem);
        if (answer is null)
        {
            return null;
        }

        problem = string.Empty;
        return new InventoryResult(
            Groups(answer, knownIds),
            Texts(answer.Concerns, knownIds, MaxConcerns),
            Texts(answer.Questions, knownIds, MaxQuestions));
    }

    // Returns null when the text is not a JSON object. The parser's own message goes back to the AI in the retry.
    static InventoryReply? TryParse(string text, out string problem)
    {
        try
        {
            var answer = JsonSerializer.Deserialize<InventoryReply>(text, ReplyOptions);
            problem = answer is null ? "it is not a JSON object" : string.Empty;
            return answer;
        }
        catch (JsonException ex)
        {
            problem = ex.Message.TrimEnd('.');
            return null;
        }
    }

    static List<ResultGroup> Groups(InventoryReply answer, IReadOnlySet<string> knownIds)
    {
        return (answer.Groups ?? [])
            .Where(group => group is not null)
            .Select(group => CleanGroup(group!, knownIds))
            .Where(group => group is not null)
            .Take(MaxGroups)
            .Select(group => group!)
            .ToList();
    }

    // A group with no known device is no group, so it is dropped. A main device that is not in the group is replaced by the first one.
    static ResultGroup? CleanGroup(InventoryGroupReply group, IReadOnlySet<string> knownIds)
    {
        var entityIds = KnownIds(group.EntityIds, knownIds);
        if (entityIds.Count == 0)
        {
            return null;
        }

        var main = Trimmed(group.MainEntityId);
        var mainId = main is not null && entityIds.Contains(main) ? main : entityIds[0];
        var title = Cut(Trimmed(group.Title) ?? mainId, MaxTitleLength);
        var reason = Cut(Trimmed(group.Reason) ?? string.Empty, MaxTextLength);

        return new ResultGroup(title, entityIds, mainId, CleanSuggestion(group.Suggestion), reason);
    }

    static List<EntityText> Texts(List<EntityTextReply?>? items, IReadOnlySet<string> knownIds, int max)
    {
        return (items ?? [])
            .Where(item => item is not null && !string.IsNullOrWhiteSpace(item.Text))
            .Select(item => new EntityText(KnownIds(item!.EntityIds, knownIds), Cut(item.Text!.Trim(), MaxTextLength)))
            .Take(max)
            .ToList();
    }

    // Only the ids the input held are kept, each once, in the order the AI gave them.
    static List<string> KnownIds(List<string?>? ids, IReadOnlySet<string> knownIds)
    {
        return (ids ?? [])
            .Select(Trimmed)
            .Where(id => id is not null && knownIds.Contains(id))
            .Select(id => id!)
            .Distinct()
            .ToList();
    }

    static InventorySuggestion CleanSuggestion(InventorySuggestion? suggestion)
    {
        if (suggestion is null)
        {
            return new InventorySuggestion { Nicknames = [] };
        }

        return new InventorySuggestion
        {
            Room = CutOrNull(suggestion.Room, MaxRoomLength),
            Nicknames = CleanNicknames(suggestion.Nicknames),
            CanShift = suggestion.CanShift,
            PowerKw = PowerOrNull(suggestion.PowerKw),
            IsProtected = suggestion.IsProtected,
            Note = CutOrNull(suggestion.Note, MaxTextLength)
        };
    }

    static List<string> CleanNicknames(List<string>? nicknames)
    {
        return (nicknames ?? [])
            .Select(Trimmed)
            .Where(nickname => nickname is not null)
            .Select(nickname => Cut(nickname!, MaxNicknameLength))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxNicknames)
            .ToList();
    }

    // Only a draw above zero and not above MaxPowerKw is kept. The profile's own check must pass too, so the suggestion
    // can be saved as it is.
    static decimal? PowerOrNull(decimal? kw)
    {
        if (kw is not decimal value || value <= 0 || value > MaxPowerKw)
        {
            return null;
        }

        var probe = new DeviceProfile { PowerKw = value };
        return DeviceProfileRules.FindProblem(probe) is null ? value : null;
    }

    static string? Trimmed(string? text)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    static string? CutOrNull(string? text, int max)
    {
        var trimmed = Trimmed(text);
        return trimmed is null ? null : Cut(trimmed, max);
    }

    static string Cut(string text, int max)
    {
        return text.Length <= max ? text : text[..max];
    }
}
