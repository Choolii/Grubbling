using Grubbling.HomeModel;

namespace Grubbling.Inventory;

// Writes an approved suggestion into a device profile. Only what the suggestion holds is added, and what the user already
// set is kept. Pure: the caller saves the profile.
public static class SuggestionMerge
{
    public static DeviceProfile Apply(DeviceProfile profile, InventorySuggestion suggestion)
    {
        // The user's room wins over the area Home Assistant has. A suggested room is only used when there is none.
        if (string.IsNullOrWhiteSpace(profile.Room) && !string.IsNullOrWhiteSpace(suggestion.Room))
        {
            profile.Room = suggestion.Room;
        }

        profile.Nicknames = AddNicknames(profile.Nicknames, suggestion.Nicknames);

        // A suggestion only adds a "yes". A "no" could take away the default protection of a lock, or the user's own answer.
        if (suggestion.CanShift == true)
        {
            profile.CanShift = true;
        }

        // The user's own answer, even "not protected", is never overwritten. Only a profile with no answer gets one.
        if (suggestion.IsProtected == true && profile.IsProtected is null)
        {
            profile.IsProtected = true;
        }

        if (profile.PowerKw is null && suggestion.PowerKw is decimal powerKw)
        {
            profile.PowerKw = powerKw;
        }

        if (!string.IsNullOrWhiteSpace(suggestion.Note))
        {
            profile.Notes = AddNote(profile.Notes, suggestion.Note.Trim());
        }

        return profile;
    }

    // The suggested nicknames are added after the user's own. A nickname the user already has is not added again.
    static List<string> AddNicknames(List<string>? existing, List<string>? suggested)
    {
        var result = (existing ?? []).ToList();
        foreach (var nickname in suggested ?? [])
        {
            var trimmed = nickname.Trim();
            if (trimmed.Length == 0 || result.Any(item => string.Equals(item, trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            result.Add(trimmed);
        }

        return result;
    }

    // The note becomes the notes when there are none. Otherwise it goes on a new line, unless the same text is there already.
    static string AddNote(string? existing, string note)
    {
        if (string.IsNullOrWhiteSpace(existing))
        {
            return note;
        }

        if (existing.Contains(note, StringComparison.Ordinal))
        {
            return existing;
        }

        return $"{existing}\n{note}";
    }
}

