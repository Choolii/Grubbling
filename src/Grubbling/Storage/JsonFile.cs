using System.Text.Json;

namespace Grubbling.Storage;

// Reads and writes one JSON file in the data folder. HomeStore and InstructionStore both use it, so the
// atomic write and the lock live in one place and cannot drift apart.
public sealed class JsonFile<T>(string filePath) where T : new()
{
    // Web defaults write camelCase, the same as the HTTP API, so the file and the API read alike.
    static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    // Requests can overlap. One lock stops two writes from mixing, and stops a read-change-write from losing a change.
    // Keep one JsonFile per file on disk. A second instance would have its own lock and lose that protection.
    readonly SemaphoreSlim gate = new(1, 1);

    public string FilePath { get; } = filePath;

    public async Task<T> LoadAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            return await ReadFileAsync(ct);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SaveAsync(T data, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            await WriteFileAsync(data, ct);
        }
        finally
        {
            gate.Release();
        }
    }

    // Read, change and write happen under one lock, so no other request can slip in between.
    // If change throws, nothing is written and the file stays as it was.
    public async Task ChangeAsync(Action<T> change, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var data = await ReadFileAsync(ct);
            change(data);
            await WriteFileAsync(data, ct);
        }
        finally
        {
            gate.Release();
        }
    }

    // Callers hold the gate. A missing file is a new, empty value, not an error.
    // A corrupt file is an error. Every write reads the file first, so a broken file stops the write
    // and stays on disk for the user to look at.
    async Task<T> ReadFileAsync(CancellationToken ct)
    {
        if (!File.Exists(FilePath))
        {
            return new T();
        }

        await using var stream = File.OpenRead(FilePath);
        try
        {
            var data = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, ct);
            return data ?? new T();
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"{FilePath} is not valid JSON. Fix or move the file. Grubbling will not overwrite it.", ex);
        }
    }

    // Callers hold the gate. Write a temp file, then move it over the real one. A crash halfway
    // leaves the old file whole, instead of a cut-off JSON file that nothing can read.
    async Task WriteFileAsync(T data, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);

        var tempPath = FilePath + ".tmp";
        var json = JsonSerializer.Serialize(data, JsonOptions);
        await File.WriteAllTextAsync(tempPath, json, ct);
        File.Move(tempPath, FilePath, overwrite: true);
    }
}
