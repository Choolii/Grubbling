using System.Globalization;
using System.Text.RegularExpressions;

namespace Grubbling.Inventory;

// Sorts the groups of a run for the page. A group is worth a look when it has something to decide beyond a nickname: a
// power, a shift, a protection or a note in its suggestion, a question or concern about it, or a measured power in its use
// line. The rest of the open groups only have a name to suggest. Pure.
public static class InventoryFocus
{
    // "On 21 h this week, mostly 01–04, 2.1 kW" -> 2.1
    static readonly Regex UsePower = new(@"([0-9]+(?:\.[0-9]+)?) kW", RegexOptions.Compiled);

    // Index is the group's place in the run, which the approve and dismiss calls use.
    public static InventoryFocusResult Split(List<InventoryGroup> groups, List<EntityText> questions, List<EntityText> concerns)
    {
        var asked = IdsOf(questions);
        var warned = IdsOf(concerns);

        var open = new List<(GroupItem Item, bool Asked, bool Worth, decimal Power)>();
        var decided = new List<GroupItem>();

        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            var item = new GroupItem(index, group);

            if (group.Approved || group.Dismissed)
            {
                decided.Add(item);
                continue;
            }

            var isAsked = group.Entities.Any(entity => asked.Contains(entity.EntityId));
            var isWarned = group.Entities.Any(entity => warned.Contains(entity.EntityId));
            var hasUsePower = UsePowerOf(group) is not null;
            var worth = isAsked || isWarned || hasUsePower || HasSomethingToSuggest(group.Suggestion);

            open.Add((item, isAsked, worth, PowerOf(group)));
        }

        var focus = open
            .Where(entry => entry.Worth)
            .OrderByDescending(entry => entry.Asked)
            .ThenByDescending(entry => entry.Power)
            .ThenBy(entry => entry.Item.Group.Title, StringComparer.OrdinalIgnoreCase)
            .Select(entry => entry.Item)
            .ToList();

        var rest = open
            .Where(entry => !entry.Worth)
            .OrderBy(entry => entry.Item.Group.Title, StringComparer.OrdinalIgnoreCase)
            .Select(entry => entry.Item)
            .ToList();

        return new InventoryFocusResult(focus, rest, decided);
    }

    static bool HasSomethingToSuggest(InventorySuggestion suggestion)
    {
        return suggestion.PowerKw is not null
            || suggestion.CanShift is not null
            || suggestion.IsProtected is not null
            || !string.IsNullOrWhiteSpace(suggestion.Note);
    }

    // The measured power wins over the AI's figure, because the AI may only have read it from the same line.
    static decimal PowerOf(InventoryGroup group)
    {
        return UsePowerOf(group) ?? group.Suggestion.PowerKw ?? 0m;
    }

    static decimal? UsePowerOf(InventoryGroup group)
    {
        if (group.Use is null)
        {
            return null;
        }

        var match = UsePower.Match(group.Use);
        if (!match.Success)
        {
            return null;
        }

        return decimal.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    static HashSet<string> IdsOf(List<EntityText> texts)
    {
        return texts.SelectMany(text => text.EntityIds).ToHashSet();
    }
}

// The groups of a run as the page draws them: the ones worth a look first, the ones with only a name to suggest, and
// the ones the user has decided.
public sealed record InventoryFocusResult(List<GroupItem> Focus, List<GroupItem> Rest, List<GroupItem> Decided);

// A group with its place in the run, so the page can approve or dismiss it.
public sealed record GroupItem(int Index, InventoryGroup Group);
