using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Heat;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The tool saves the heat model of one building under the agent's name, removes a building, and refuses what is missing or too long.
public sealed class WriteHeatModelToolTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 6, 5, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task SavesTheTextForTheBuilding_UnderTheAgentsName()
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));

        var answer = await Run(store, "{\"building\":\"House\",\"text\":\"Loses about 0.3 °C an hour.\"}");

        Assert.True(answer.GetProperty("ok").GetBoolean());
        var model = Assert.Single(await store.LoadAsync());
        Assert.Equal("House", model.Building);
        Assert.Equal("Loses about 0.3 °C an hour.", model.Text);
        Assert.Equal("Sauna watch", model.AgentName);
        Assert.Equal(Now, model.WrittenUtc);
    }

    [Theory]
    [InlineData("{\"text\":\"Loses heat.\"}", "building is needed: the name of the building, such as House.")]
    [InlineData("{\"building\":\"House\"}", "text is needed: the heat model to save.")]
    [InlineData("{\"building\":\"House\",\"text\":\"   \"}", "text is needed: the heat model to save.")]
    public async Task MissingPartsAreAnError(string arguments, string error)
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));

        var answer = await Run(store, arguments);

        Assert.Equal(error, answer.GetProperty("error").GetString());
        Assert.Empty(await store.LoadAsync());
    }

    [Fact]
    public async Task TextLongerThanTheLimitIsAnError()
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));
        var text = new string('h', HeatModel.MaxLength + 1);

        var answer = await Run(store, $"{{\"building\":\"House\",\"text\":\"{text}\"}}");

        Assert.Equal("text is at most 1200 characters.", answer.GetProperty("error").GetString());
        Assert.Empty(await store.LoadAsync());
    }

    [Fact]
    public async Task RemovesABuilding()
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));
        await store.SaveAsync(new HeatModel { Building = "Garage", Text = "Text." });

        var answer = await Run(store, "{\"building\":\"garage\",\"remove\":true}");

        Assert.Equal("garage", answer.GetProperty("removed").GetString());
        Assert.Empty(await store.LoadAsync());
        Assert.Equal("No heat model is saved for garage.", (await Run(store, "{\"building\":\"garage\",\"remove\":true}")).GetProperty("error").GetString());
    }

    [Fact]
    public async Task ATestRunSavesNothing()
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));

        var answer = await Run(store, "{\"building\":\"House\",\"text\":\"Loses about 0.3 °C an hour.\"}", testRun: true);

        Assert.True(answer.GetProperty("testRun").GetBoolean());
        Assert.Empty(await store.LoadAsync());
    }

    static async Task<JsonElement> Run(HeatModelStore store, string argumentsJson, bool testRun = false)
    {
        var tool = new WriteHeatModelTool(store, new ManualTimeProvider(Now));
        var context = new AgentToolContext(AgentRig.WholeHomeAgent("write_heat_model"), TimeZoneInfo.Utc, "run0001", testRun, new Dictionary<string, string>());
        using var arguments = JsonDocument.Parse(argumentsJson);

        var answer = await tool.RunAsync(arguments.RootElement.Clone(), context, CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
