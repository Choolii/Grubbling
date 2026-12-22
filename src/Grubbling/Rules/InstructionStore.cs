using Grubbling.Settings;
using Grubbling.Storage;

namespace Grubbling.Rules;

// Keeps every instruction in one JSON file. Register it as a singleton: the JsonFile inside holds the lock
// for that file, and the cache below is only correct when there is one store.
public sealed class InstructionStore(GrubblingSettings settings)
{
    const string FileName = "instructions.json";

    readonly JsonFile<InstructionData> file = new(Path.Combine(settings.DataDirectory, FileName));

    // The state-change path reads this list for every change in the home, so the parsed list is kept after the first load.
    // Every save and delete clears it. This store is the only writer, so the cache cannot go stale.
    InstructionData? cache;

    readonly SemaphoreSlim gate = new(1, 1);

    // Counts the saves and deletes. A reader that keeps something worked out from the instructions (see WatchedDevices)
    // compares it with the count it saw, and works it out again only when it moved.
    int changes;

    public int Changes => Volatile.Read(ref changes);

    // Readers get copies. A caller that changes an instruction without saving it must not change the cache.
    public async Task<List<Instruction>> ListAsync(CancellationToken ct = default)
    {
        var data = await LoadCachedAsync(ct);
        return data.Instructions.Select(instruction => JsonCopy.Of(instruction)).ToList();
    }

    public async Task<Instruction?> GetAsync(string id, CancellationToken ct = default)
    {
        var data = await LoadCachedAsync(ct);
        var found = data.Instructions.FirstOrDefault(instruction => instruction.Id == id);
        return found is null ? null : JsonCopy.Of(found);
    }

    // Adds the instruction, or replaces the one with the same id. Sets UpdatedUtc and Version on the instance passed in.
    // Throws InstructionConflictException when the stored copy changed since the instruction was loaded.
    public async Task SaveAsync(Instruction instruction, CancellationToken ct = default)
    {
        await WriteAsync(data => Upsert(data, instruction), ct);
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        var found = false;

        await WriteAsync(data =>
        {
            found = data.Instructions.RemoveAll(instruction => instruction.Id == id) > 0;
        }, ct);

        return found;
    }

    async Task<InstructionData> LoadCachedAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            cache ??= await file.LoadAsync(ct);
            return cache;
        }
        finally
        {
            gate.Release();
        }
    }

    // The cache is cleared even when the write fails. The next read then goes to the file, which is the truth.
    async Task WriteAsync(Action<InstructionData> change, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            await file.ChangeAsync(change, ct);
        }
        finally
        {
            cache = null;
            Interlocked.Increment(ref changes);
            gate.Release();
        }
    }

    // Replaces in place, so an edited instruction keeps its position in the list.
    static void Upsert(InstructionData data, Instruction instruction)
    {
        var index = data.Instructions.FindIndex(existing => existing.Id == instruction.Id);
        var stored = index < 0 ? null : data.Instructions[index];
        RequireLoadedVersion(stored, instruction);

        instruction.Version++;
        instruction.UpdatedUtc = DateTimeOffset.UtcNow;

        if (index < 0)
        {
            data.Instructions.Add(instruction);
            return;
        }

        data.Instructions[index] = instruction;
    }

    // A new instruction has version 0 and nothing stored yet. Anything else must still match the stored version.
    // A loaded instruction with nothing stored was deleted meanwhile. It must not come back, so that is a conflict too.
    static void RequireLoadedVersion(Instruction? stored, Instruction instruction)
    {
        if (stored is null && instruction.Version == 0)
        {
            return;
        }

        if (stored is not null && stored.Version == instruction.Version)
        {
            return;
        }

        throw new InstructionConflictException();
    }
}
