using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Heat;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

// The tool reads back the heat model saved last, so a later run can build on it.
public sealed class GetHeatModelToolTests
{
    [Fact]
    public async Task ReturnsEachBuilding_WithWhoWroteItAndWhen()
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));
        await store.SaveAsync(new HeatModel
        {
            Building = "House",
            Text = "Loses about 0.3 °C an hour at 0 °C outside.",
            AgentName = "Heat model",
            WrittenUtc = new DateTimeOffset(2026, 11, 6, 2, 30, 0, TimeSpan.Zero)
        });

        var answer = await Run(store);

        var building = Assert.Single(answer.GetProperty("buildings").EnumerateArray());
        Assert.Equal("House", building.GetProperty("building").GetString());
        Assert.Equal("Loses about 0.3 °C an hour at 0 °C outside.", building.GetProperty("text").GetString());
        Assert.Equal("Heat model", building.GetProperty("writtenBy").GetString());
        Assert.Equal("2026-11-06 02:30", building.GetProperty("written").GetString());
    }

    [Fact]
    public async Task SaysSoWhenNoModelIsSaved()
    {
        using var folder = new TempDirectory();
        var store = new HeatModelStore(TestSettings.For(folder.Folder));

        var answer = await Run(store);

        Assert.Empty(answer.GetProperty("buildings").EnumerateArray());
        Assert.Equal("No heat model is saved yet.", answer.GetProperty("note").GetString());
    }

    static async Task<JsonElement> Run(HeatModelStore store)
    {
        var tool = new GetHeatModelTool(store);
        var context = new AgentToolContext(AgentRig.WholeHomeAgent("get_heat_model"), TimeZoneInfo.Utc, "run0001", false, new Dictionary<string, string>());
        using var arguments = JsonDocument.Parse("{}");

        var answer = await tool.RunAsync(arguments.RootElement.Clone(), context, CancellationToken.None);

        using var document = JsonDocument.Parse(answer);
        return document.RootElement.Clone();
    }
}
