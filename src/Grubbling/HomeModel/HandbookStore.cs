namespace Grubbling.HomeModel;

// The handbooks, kept in home.json with the rest of the home. Every write goes through HomeStore, so the file keeps one lock.
public sealed class HandbookStore(HomeStore home, TimeProvider timeProvider)
{
    public async Task<List<Handbook>> ListAsync(CancellationToken ct = default)
    {
        var data = await home.LoadAsync(ct);
        return data.Handbooks;
    }

    public async Task<Handbook?> GetAsync(string id, CancellationToken ct = default)
    {
        var all = await ListAsync(ct);
        return all.FirstOrDefault(handbook => handbook.Id == id);
    }

    // The handbooks one entity is part of, such as those of the device an instruction changes.
    public static List<Handbook> Of(List<Handbook> handbooks, string? entityId)
    {
        if (entityId is null)
        {
            return [];
        }

        return handbooks
            .Where(handbook => handbook.Parts.Any(part => part.EntityId == entityId))
            .ToList();
    }

    public async Task<Handbook> CreateAsync(string name, List<HandbookPart> parts, CancellationToken ct = default)
    {
        var handbook = new Handbook
        {
            Name = name.Trim(),
            Parts = parts,
            CreatedUtc = timeProvider.GetUtcNow()
        };

        await home.ChangeAsync(data => data.Handbooks.Add(handbook), ct);
        return handbook;
    }

    // The name and the parts. The lines are kept as they are. False when there is no such handbook.
    public async Task<bool> UpdateAsync(string id, string name, List<HandbookPart> parts, CancellationToken ct = default)
    {
        var found = false;
        await home.ChangeAsync(data =>
        {
            var handbook = data.Handbooks.FirstOrDefault(item => item.Id == id);
            if (handbook is null)
            {
                return;
            }

            handbook.Name = name.Trim();
            handbook.Parts = parts;
            found = true;
        }, ct);

        return found;
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        var found = false;
        await home.ChangeAsync(data => found = data.Handbooks.RemoveAll(item => item.Id == id) > 0, ct);
        return found;
    }

    // Null when there is no such handbook, or it is full. The caller checked the text.
    public async Task<HandbookNote?> AddNoteAsync(string id, string text, string from, CancellationToken ct = default)
    {
        HandbookNote? added = null;
        await home.ChangeAsync(data =>
        {
            var handbook = data.Handbooks.FirstOrDefault(item => item.Id == id);
            if (handbook is null || handbook.Notes.Count >= Handbook.MaxNotes)
            {
                return;
            }

            added = new HandbookNote { Text = text.Trim(), From = from, AddedUtc = timeProvider.GetUtcNow() };
            handbook.Notes.Add(added);
        }, ct);

        return added;
    }

    public async Task<bool> DeleteNoteAsync(string id, string noteId, CancellationToken ct = default)
    {
        var found = false;
        await home.ChangeAsync(data =>
        {
            var handbook = data.Handbooks.FirstOrDefault(item => item.Id == id);
            found = handbook is not null && handbook.Notes.RemoveAll(note => note.Id == noteId) > 0;
        }, ct);

        return found;
    }
}
