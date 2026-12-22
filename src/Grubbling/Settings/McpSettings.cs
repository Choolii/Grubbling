using System.Security.Cryptography;
using System.Text;
using Grubbling.Storage;

namespace Grubbling.Settings;

// The MCP endpoint's switch and its clients. Each client, such as an assistant on another machine, has its own name and
// token, so one can be taken away without the others noticing. Only a hash of each token is kept: a token is shown once,
// when it is made. Stored in mcp.json. A singleton: the listener reads the clients on every request.
public sealed class McpSettings
{
    public const int DefaultPort = 8098;

    public const int MaxClients = 10;

    public const int MaxNameLength = 40;

    // The name a token from before clients existed gets, so the assistant that uses it keeps working.
    public const string EarlierTokenName = "Earlier token";

    // How often a client's last use is written to the file. Every request would be too many writes.
    static readonly TimeSpan UsedWriteEvery = TimeSpan.FromHours(1);

    readonly JsonFile<McpSettingsFile> file;
    readonly SemaphoreSlim gate = new(1, 1);
    readonly TimeProvider timeProvider;
    McpSettingsSnapshot current = new(false, []);

    public McpSettings(GrubblingSettings settings, TimeProvider? timeProvider = null, int port = DefaultPort)
    {
        if (port is < 1 or > 65535 || port == 8099)
        {
            throw new ArgumentOutOfRangeException(nameof(port), "MCP port must be valid and cannot be the ingress port 8099.");
        }

        Port = port;
        this.timeProvider = timeProvider ?? TimeProvider.System;
        file = new JsonFile<McpSettingsFile>(Path.Combine(settings.DataDirectory, "mcp.json"));
    }

    public int Port { get; }

    internal McpSettingsSnapshot Current => Volatile.Read(ref current);

    public McpSettingsView View
    {
        get
        {
            var state = Current;
            var clients = state.Clients.Select(ViewOf).ToList();
            return new McpSettingsView(state.Enabled, Port, clients);
        }
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var data = await file.LoadAsync(ct);
            var clients = data.Clients;

            // A token from before clients existed becomes the first client, with the same token.
            if (!string.IsNullOrWhiteSpace(data.Token) && clients.Count == 0)
            {
                clients = [NewClient(EarlierTokenName, data.Token)];
                await file.SaveAsync(new McpSettingsFile { Enabled = data.Enabled, Clients = clients }, ct);
            }

            Volatile.Write(ref current, new McpSettingsSnapshot(data.Enabled && clients.Count > 0, clients));
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<McpSettingsView> SetEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var state = Current;
            if (enabled && state.Clients.Count == 0)
            {
                throw new McpSettingsInputException("Add a client before enabling MCP.");
            }

            await SaveAsync(state with { Enabled = enabled }, ct);
            return View;
        }
        finally
        {
            gate.Release();
        }
    }

    // Makes a client and its token. The token is returned only here.
    public async Task<McpNewClient> AddClientAsync(string? name, CancellationToken ct = default)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        await gate.WaitAsync(ct);
        try
        {
            var state = Current;
            CheckName(trimmed, state.Clients);
            if (state.Clients.Count >= MaxClients)
            {
                throw new McpSettingsInputException($"At most {MaxClients} clients. Remove one first.");
            }

            var token = NewToken();
            var client = NewClient(trimmed, token);
            await SaveAsync(state with { Clients = [.. state.Clients, client] }, ct);
            return new McpNewClient(ViewOf(client), token);
        }
        finally
        {
            gate.Release();
        }
    }

    // A new token for the client. Its old token stops working at once. Null when there is no such client.
    public async Task<McpNewClient?> NewTokenAsync(string id, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var state = Current;
            var client = state.Clients.FirstOrDefault(item => item.Id == id);
            if (client is null)
            {
                return null;
            }

            var token = NewToken();
            var changed = client with { TokenHash = Hash(token) };
            await SaveAsync(state with { Clients = Replace(state.Clients, changed) }, ct);
            return new McpNewClient(ViewOf(changed), token);
        }
        finally
        {
            gate.Release();
        }
    }

    // Gives the client the right to change Grubbling, or takes it away. Null when there is no such client.
    public async Task<McpClientView?> SetCanChangeAsync(string id, bool canChange, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var state = Current;
            var client = state.Clients.FirstOrDefault(item => item.Id == id);
            if (client is null)
            {
                return null;
            }

            var changed = client with { CanChange = canChange };
            await SaveAsync(state with { Clients = Replace(state.Clients, changed) }, ct);
            return ViewOf(changed);
        }
        finally
        {
            gate.Release();
        }
    }

    // Takes the client away. Without clients nobody can connect, so MCP is turned off too. False when there is no such client.
    public async Task<bool> RemoveClientAsync(string id, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var state = Current;
            var left = state.Clients.Where(item => item.Id != id).ToList();
            if (left.Count == state.Clients.Count)
            {
                return false;
            }

            await SaveAsync(new McpSettingsSnapshot(state.Enabled && left.Count > 0, left), ct);
            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    // The client whose token this is, or null. Every client is compared, in fixed time, so the time taken tells nothing.
    // The client's last use is noted, and written at most once an hour.
    public async Task<McpClientView?> FindClientAsync(string token, CancellationToken ct = default)
    {
        var supplied = Hash(token);
        McpClientEntry? found = null;
        foreach (var client in Current.Clients)
        {
            if (CryptographicOperations.FixedTimeEquals(Convert.FromHexString(client.TokenHash), Convert.FromHexString(supplied)))
            {
                found = client;
            }
        }

        if (found is null)
        {
            return null;
        }

        await NoteUsedAsync(found.Id, ct);
        return ViewOf(found);
    }

    async Task NoteUsedAsync(string id, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var client = Current.Clients.FirstOrDefault(item => item.Id == id);
        if (client?.LastUsedUtc is { } last && now - last < UsedWriteEvery)
        {
            return;
        }

        await gate.WaitAsync(ct);
        try
        {
            var state = Current;
            var latest = state.Clients.FirstOrDefault(item => item.Id == id);
            if (latest is not null)
            {
                await SaveAsync(state with { Clients = Replace(state.Clients, latest with { LastUsedUtc = now }) }, ct);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    McpClientEntry NewClient(string name, string token)
    {
        return new McpClientEntry(Guid.NewGuid().ToString("N")[..8], name, Hash(token), timeProvider.GetUtcNow(), null);
    }

    static void CheckName(string name, List<McpClientEntry> clients)
    {
        if (name.Length == 0)
        {
            throw new McpSettingsInputException("Give the client a name, such as the assistant that uses it.");
        }

        if (name.Length > MaxNameLength)
        {
            throw new McpSettingsInputException($"The name is at most {MaxNameLength} characters.");
        }

        if (clients.Any(client => string.Equals(client.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new McpSettingsInputException($"There is already a client called {name}.");
        }
    }

    static List<McpClientEntry> Replace(List<McpClientEntry> clients, McpClientEntry changed)
    {
        return clients.Select(item => item.Id == changed.Id ? changed : item).ToList();
    }

    static McpClientView ViewOf(McpClientEntry client)
    {
        return new McpClientView(client.Id, client.Name, client.CreatedUtc, client.LastUsedUtc, client.CanChange);
    }

    static string NewToken()
    {
        return $"pxm_{Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant()}";
    }

    static string Hash(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    async Task SaveAsync(McpSettingsSnapshot state, CancellationToken ct)
    {
        await file.SaveAsync(new McpSettingsFile { Enabled = state.Enabled, Clients = state.Clients }, ct);
        Volatile.Write(ref current, state);
    }
}

internal sealed record McpSettingsSnapshot(bool Enabled, List<McpClientEntry> Clients);

// One client as it is stored. TokenHash is the SHA-256 of its token, in hex.
// CanChange is the right to use the tools that change Grubbling. It is off until the user turns it on.
public sealed record McpClientEntry(string Id, string Name, string TokenHash, DateTimeOffset CreatedUtc, DateTimeOffset? LastUsedUtc, bool CanChange = false);

// A client as the page sees it, without its token.
public sealed record McpClientView(string Id, string Name, DateTimeOffset CreatedUtc, DateTimeOffset? LastUsedUtc, bool CanChange);

// A client that was just made or given a new token. The token is shown once.
public sealed record McpNewClient(McpClientView Client, string Token);

public sealed record McpSettingsView(bool Enabled, int Port, List<McpClientView> Clients);

public sealed class McpSettingsInputException(string message) : Exception(message);

// The shape of mcp.json. Token is the single token from before clients existed. It is read once and moved into Clients.
public sealed class McpSettingsFile
{
    public bool Enabled { get; set; }

    public string? Token { get; set; }

    public List<McpClientEntry> Clients { get; set; } = [];
}
