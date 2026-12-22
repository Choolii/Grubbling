using Grubbling.HomeModel;

namespace Grubbling.Inventory;

// Writes the user's approvals into the devices. An approved group writes its suggestion into the profile of its main device,
// through the same checks as the Devices page. A dismissed group writes nothing.
public sealed class InventoryApprover(InventoryStore store, HomeStore home, DeviceSaver saver)
{
    public async Task ApproveAsync(int index, CancellationToken ct)
    {
        var run = await RequireDoneAsync(ct);
        var group = GroupAt(run, index);
        if (group.Approved || group.Dismissed)
        {
            throw new InventoryStateException("This group is already approved or dismissed.");
        }

        var profiles = await ProfilesAsync([group], ct);
        await SaveOrThrowAsync(profiles, ct);

        await MarkAsync(index, group, saved => saved.Approved = true, ct);
    }

    public async Task DismissAsync(int index, CancellationToken ct)
    {
        var run = await RequireDoneAsync(ct);
        var group = GroupAt(run, index);
        if (group.Approved)
        {
            throw new InventoryStateException("An approved group cannot be dismissed.");
        }

        await MarkAsync(index, group, saved => saved.Dismissed = true, ct);
    }

    // Every group that is neither approved nor dismissed. The devices are saved in one write, and so are the groups.
    public async Task<int> ApproveAllAsync(CancellationToken ct)
    {
        var run = await RequireDoneAsync(ct);
        var pending = run.Groups.Where(IsPending).ToList();
        if (pending.Count == 0)
        {
            return 0;
        }

        var profiles = await ProfilesAsync(pending, ct);
        await SaveOrThrowAsync(profiles, ct);

        await store.ChangeAsync(saved =>
        {
            foreach (var group in saved.Groups.Where(IsPending))
            {
                group.Approved = true;
            }
        }, ct);

        return pending.Count;
    }

    // The groups may have been replaced (by an answer or a new run) since the page showed them. The mark goes on only when
    // the group at that place is still the same one, so a stale click never marks another group.
    async Task MarkAsync(int index, InventoryGroup group, Action<InventoryGroup> mark, CancellationToken ct)
    {
        var marked = false;

        await store.ChangeAsync(saved =>
        {
            if (index < saved.Groups.Count && saved.Groups[index].MainEntityId == group.MainEntityId)
            {
                mark(saved.Groups[index]);
                marked = true;
            }
        }, ct);

        if (!marked)
        {
            throw new InventoryStateException("The groups changed. Reload the page and try again.");
        }
    }

    static bool IsPending(InventoryGroup group)
    {
        return !group.Approved && !group.Dismissed;
    }

    static InventoryGroup GroupAt(InventoryRun run, int index)
    {
        if (index < 0 || index >= run.Groups.Count)
        {
            throw new InventoryGroupNotFoundException(index);
        }

        return run.Groups[index];
    }

    async Task<InventoryRun> RequireDoneAsync(CancellationToken ct)
    {
        var run = await store.LoadAsync(ct);
        if (run is null || run.Status != InventoryStatus.Done)
        {
            throw new InventoryStateException("Run the inventory first. Its groups can be approved once the run is done.");
        }

        return run;
    }

    // One profile per main device, so two groups that name the same device add into the same profile.
    async Task<List<DeviceProfile>> ProfilesAsync(IEnumerable<InventoryGroup> groups, CancellationToken ct)
    {
        var data = await home.LoadAsync(ct);
        var profiles = new Dictionary<string, DeviceProfile>();

        foreach (var group in groups)
        {
            if (!profiles.TryGetValue(group.MainEntityId, out var profile))
            {
                profile = data.Devices.FirstOrDefault(device => device.EntityId == group.MainEntityId)
                    ?? new DeviceProfile { EntityId = group.MainEntityId };
                profiles[group.MainEntityId] = profile;
            }

            SuggestionMerge.Apply(profile, group.Suggestion);
        }

        return profiles.Values.ToList();
    }

    async Task SaveOrThrowAsync(List<DeviceProfile> profiles, CancellationToken ct)
    {
        var result = await saver.SaveAllAsync(profiles, ct);
        if (!result.Saved)
        {
            throw new InventorySaveException(result.Problem ?? string.Empty, result.NotFound);
        }
    }
}

