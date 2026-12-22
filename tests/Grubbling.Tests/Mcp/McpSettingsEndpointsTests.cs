using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Mcp;

// The MCP page: clients with their own tokens, shown once, a new token per client, and removing one without the others.
public sealed class McpSettingsEndpointsTests
{
    [Fact]
    public async Task AClientsTokenIsShownOnce_AndTheSwitchControlsAccess()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var empty = await client.GetFromJsonAsync<JsonElement>("/api/mcp");
        Assert.False(empty.GetProperty("enabled").GetBoolean());
        Assert.Empty(empty.GetProperty("clients").EnumerateArray());

        var added = await (await client.PostAsJsonAsync("/api/mcp/clients", new { name = "Hermes" })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("pxm_", added.GetProperty("token").GetString());
        Assert.Equal("Hermes", added.GetProperty("client").GetProperty("name").GetString());

        var enabled = await client.PutAsJsonAsync("/api/mcp", new { enabled = true });
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        var settings = await enabled.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(settings.GetProperty("enabled").GetBoolean());
        var listed = Assert.Single(settings.GetProperty("clients").EnumerateArray());
        Assert.False(listed.TryGetProperty("token", out _));
        Assert.False(listed.TryGetProperty("tokenHash", out _));

        var reloaded = new McpSettings(TestSettings.For(rig.App.DataDirectory));
        await reloaded.LoadAsync();
        Assert.True(reloaded.View.Enabled);
        Assert.Equal("Hermes", Assert.Single(reloaded.View.Clients).Name);
    }

    [Fact]
    public async Task CannotEnableUntilAClientIsAdded()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();

        var response = await client.PutAsJsonAsync("/api/mcp", new { enabled = true });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False((await client.GetFromJsonAsync<JsonElement>("/api/mcp")).GetProperty("enabled").GetBoolean());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Hermes")]
    public async Task AClientNeedsANewName(string name)
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();
        await client.PostAsJsonAsync("/api/mcp/clients", new { name = "hermes" });

        var response = await client.PostAsJsonAsync("/api/mcp/clients", new { name });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task EachClientHasItsOwnToken_AndRemovingOneLeavesTheOther()
    {
        using var folder = new TempDirectory();
        var settings = new McpSettings(TestSettings.For(folder.Folder));
        await settings.LoadAsync();
        var hermes = await settings.AddClientAsync("Hermes");
        var claude = await settings.AddClientAsync("Claude Code");
        await settings.SetEnabledAsync(true);

        Assert.Equal("Hermes", (await settings.FindClientAsync(hermes.Token))?.Name);
        Assert.Equal("Claude Code", (await settings.FindClientAsync(claude.Token))?.Name);
        Assert.Null(await settings.FindClientAsync("pxm_wrong"));

        Assert.True(await settings.RemoveClientAsync(hermes.Client.Id));

        Assert.Null(await settings.FindClientAsync(hermes.Token));
        Assert.NotNull(await settings.FindClientAsync(claude.Token));
        Assert.True(settings.View.Enabled);
    }

    [Fact]
    public async Task ANewToken_StopsTheOldOne()
    {
        using var folder = new TempDirectory();
        var settings = new McpSettings(TestSettings.For(folder.Folder));
        await settings.LoadAsync();
        var first = await settings.AddClientAsync("Hermes");

        var second = await settings.NewTokenAsync(first.Client.Id);

        Assert.NotNull(second);
        Assert.Null(await settings.FindClientAsync(first.Token));
        Assert.NotNull(await settings.FindClientAsync(second.Token));
        Assert.Null(await settings.NewTokenAsync("missing"));
    }

    [Fact]
    public async Task AClient_OnlyReads_UntilTheRightToChangeIsGiven()
    {
        await using var rig = new PlannerRig();
        using var client = rig.App.CreateClient();
        var added = await (await client.PostAsJsonAsync("/api/mcp/clients", new { name = "Claude Code" })).Content.ReadFromJsonAsync<JsonElement>();
        var id = added.GetProperty("client").GetProperty("id").GetString();
        Assert.False(added.GetProperty("client").GetProperty("canChange").GetBoolean());

        var changed = await client.PutAsJsonAsync($"/api/mcp/clients/{id}", new { canChange = true });

        Assert.True((await changed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("canChange").GetBoolean());
        var listed = Assert.Single((await client.GetFromJsonAsync<JsonElement>("/api/mcp")).GetProperty("clients").EnumerateArray());
        Assert.True(listed.GetProperty("canChange").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync("/api/mcp/clients/missing", new { canChange = true })).StatusCode);
    }

    [Fact]
    public async Task RemovingTheLastClient_TurnsMcpOff()
    {
        using var folder = new TempDirectory();
        var settings = new McpSettings(TestSettings.For(folder.Folder));
        await settings.LoadAsync();
        var only = await settings.AddClientAsync("Hermes");
        await settings.SetEnabledAsync(true);

        await settings.RemoveClientAsync(only.Client.Id);

        Assert.False(settings.View.Enabled);
    }

    [Fact]
    public async Task AConnection_NotesWhenTheClientWasLastUsed()
    {
        using var folder = new TempDirectory();
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
        var settings = new McpSettings(TestSettings.For(folder.Folder), time);
        await settings.LoadAsync();
        var made = await settings.AddClientAsync("Hermes");

        await settings.FindClientAsync(made.Token);

        Assert.Equal(time.GetUtcNow(), Assert.Single(settings.View.Clients).LastUsedUtc);
    }

    [Fact]
    public async Task ATokenFromBeforeClients_KeepsWorking_AsTheFirstClient()
    {
        using var folder = new TempDirectory();
        const string earlier = "pxm_earlier";
        Directory.CreateDirectory(folder.Folder);
        await File.WriteAllTextAsync(Path.Combine(folder.Folder, "mcp.json"), $$"""{"enabled":true,"token":"{{earlier}}"}""");
        var settings = new McpSettings(TestSettings.For(folder.Folder));

        await settings.LoadAsync();

        Assert.True(settings.View.Enabled);
        Assert.Equal(McpSettings.EarlierTokenName, (await settings.FindClientAsync(earlier))?.Name);
        Assert.DoesNotContain(earlier, await File.ReadAllTextAsync(Path.Combine(folder.Folder, "mcp.json")));
    }
}
