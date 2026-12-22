using Grubbling.Llm;
using Grubbling.Rules;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Rules;

public sealed class InstructionStoreTests
{
    [Fact]
    public async Task SaveThenRead_SeesTheSave()
    {
        // The list is cached between reads. A save must still be visible to the next read.
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        Assert.Empty(await store.ListAsync());

        var instruction = new Instruction { Text = "first words" };
        await store.SaveAsync(instruction);

        var listed = Assert.Single(await store.ListAsync());
        Assert.Equal("first words", listed.Text);
        Assert.Equal("first words", (await store.GetAsync(instruction.Id))!.Text);
    }

    [Fact]
    public async Task DeleteThenRead_DoesNotSeeTheInstruction()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var instruction = new Instruction();
        await store.SaveAsync(instruction);
        Assert.NotNull(await store.GetAsync(instruction.Id));

        await store.DeleteAsync(instruction.Id);

        Assert.Null(await store.GetAsync(instruction.Id));
        Assert.Empty(await store.ListAsync());
    }

    [Fact]
    public async Task ChangingAReadInstruction_WithoutSaving_DoesNotChangeTheNextRead()
    {
        // Readers get copies, so an edit that is never saved cannot leak into the cache.
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var instruction = new Instruction { Text = "saved words" };
        await store.SaveAsync(instruction);

        var copy = (await store.GetAsync(instruction.Id))!;
        copy.Text = "never saved";

        Assert.Equal("saved words", (await store.GetAsync(instruction.Id))!.Text);
    }

    [Fact]
    public async Task ListAsync_ReturnsEmpty_WhenFileIsMissing()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));

        var instructions = await store.ListAsync();

        Assert.Empty(instructions);
    }

    [Fact]
    public async Task SaveAsync_ThenGetAsync_ReturnsSavedInstruction()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var instruction = new Instruction
        {
            Text = "Turn the floor heat on at 06:30",
            Status = InstructionStatus.Ready,
            Rule = RuleFixtures.ActionRule("switch.turn_on", "switch.floor_heat")
        };

        await store.SaveAsync(instruction);
        var loaded = await store.GetAsync(instruction.Id);

        Assert.NotNull(loaded);
        Assert.Equal("Turn the floor heat on at 06:30", loaded.Text);
        Assert.Equal(InstructionStatus.Ready, loaded.Status);
        Assert.Equal("06:30", loaded.Rule!.Trigger!.At);
    }

    [Fact]
    public async Task GetAsync_ReturnsNull_ForUnknownId()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));

        var loaded = await store.GetAsync("missing1");

        Assert.Null(loaded);
    }

    [Fact]
    public async Task SaveAsync_ReplacesInstructionWithSameId_AndKeepsOneCopy()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var instruction = new Instruction { Text = "first words" };
        await store.SaveAsync(instruction);

        instruction.Text = "edited words";
        await store.SaveAsync(instruction);

        var instructions = await store.ListAsync();
        var saved = Assert.Single(instructions);
        Assert.Equal("edited words", saved.Text);
    }

    [Fact]
    public async Task SaveAsync_SetsUpdatedUtc()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var instruction = new Instruction();

        await store.SaveAsync(instruction);

        Assert.NotEqual(DateTimeOffset.MinValue, instruction.UpdatedUtc);
        var saved = await store.GetAsync(instruction.Id);
        Assert.Equal(instruction.UpdatedUtc, saved!.UpdatedUtc);
    }

    [Fact]
    public async Task SaveAsync_RoundTripsConversationAndGoal()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var goal = RuleFixtures.GoalFor("switch.water_heater");
        goal.RunHours = 2.5m;
        var instruction = new Instruction
        {
            Conversation = [ChatMessage.User("Heat the water before work"), ChatMessage.Assistant("Which heater?")],
            Goal = goal
        };

        await store.SaveAsync(instruction);
        var loaded = await store.GetAsync(instruction.Id);

        Assert.Equal(2, loaded!.Conversation.Count);
        Assert.Equal("user", loaded.Conversation[0].Role);
        Assert.Equal("Which heater?", loaded.Conversation[1].Content);
        var loadedGoal = loaded.Goal!;
        Assert.Equal(2.5m, loadedGoal.RunHours);
        Assert.Equal(["06:30"], loadedGoal.ReadyBy);
    }

    [Fact]
    public async Task DeleteAsync_ReturnsTrue_ForExisting_AndFalse_ForUnknownId()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var instruction = new Instruction();
        await store.SaveAsync(instruction);

        var deleted = await store.DeleteAsync(instruction.Id);
        var deletedAgain = await store.DeleteAsync(instruction.Id);

        Assert.True(deleted);
        Assert.False(deletedAgain);
        Assert.Empty(await store.ListAsync());
    }

    [Fact]
    public async Task SaveAsync_Increments_Version()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var instruction = new Instruction();

        await store.SaveAsync(instruction);
        await store.SaveAsync(instruction);

        Assert.Equal(2, instruction.Version);
        Assert.Equal(2, (await store.GetAsync(instruction.Id))!.Version);
    }

    [Fact]
    public async Task SaveAsync_Conflicts_WhenStoredVersionMovedOn()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var instruction = new Instruction();
        await store.SaveAsync(instruction);
        var loadedEarlier = (await store.GetAsync(instruction.Id))!;

        await store.SaveAsync(instruction);
        loadedEarlier.Text = "stale edit";

        await Assert.ThrowsAsync<InstructionConflictException>(() => store.SaveAsync(loadedEarlier));
        Assert.NotEqual("stale edit", (await store.GetAsync(instruction.Id))!.Text);
    }

    [Fact]
    public async Task SaveAsync_DoesNotRecreate_AnInstructionThatWasDeleted()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var instruction = new Instruction();
        await store.SaveAsync(instruction);
        await store.DeleteAsync(instruction.Id);

        await Assert.ThrowsAsync<InstructionConflictException>(() => store.SaveAsync(instruction));

        Assert.Empty(await store.ListAsync());
    }

    [Fact]
    public async Task SaveAsync_TwentyParallelCalls_AllPersist()
    {
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));

        var saves = Enumerable.Range(0, 20)
            .Select(index => store.SaveAsync(new Instruction { Text = $"instruction {index}" }))
            .ToList();
        await Task.WhenAll(saves);

        var instructions = await store.ListAsync();
        Assert.Equal(20, instructions.Count);
        Assert.Equal(20, instructions.Select(instruction => instruction.Id).Distinct().Count());
    }

    [Fact]
    public async Task SaveThenRead_KeepsAdjustmentAndAssumptions()
    {
        // The file is read again after a save, so this is a real round trip through the JSON.
        using var folder = new TempDirectory();
        var store = new InstructionStore(TestSettings.For(folder.Folder));
        var instruction = new Instruction
        {
            Text = "Save money when electricity is most expensive",
            Status = InstructionStatus.Active,
            Adjustment = new Adjustment
            {
                EntityId = "climate.luftvarmepump",
                MinValue = 17m,
                MaxValue = 21m,
                GuardSensorIds = ["sensor.vardagsrum"],
                GuardBelow = 20m,
                Intent = "Save money when electricity is most expensive."
            },
            Assumptions = ["Back to the setting the heat pump has when a change starts (21 °C now)."]
        };
        await store.SaveAsync(instruction);

        var loaded = (await store.GetAsync(instruction.Id))!;

        Assert.Equal("climate.luftvarmepump", loaded.Adjustment!.EntityId);
        Assert.Equal(17m, loaded.Adjustment.MinValue);
        Assert.Equal(21m, loaded.Adjustment.MaxValue);
        Assert.Null(loaded.Adjustment.NormalValue);
        Assert.Equal(["sensor.vardagsrum"], loaded.Adjustment.GuardSensorIds);
        Assert.Equal(20m, loaded.Adjustment.GuardBelow);
        Assert.Equal(["Back to the setting the heat pump has when a change starts (21 °C now)."], loaded.Assumptions);
    }

    [Fact]
    public async Task ListAsync_LoadsOlderFile_WithoutAdjustmentOrAssumptions()
    {
        // Instructions saved before adjustments existed have no such fields. They must still load, with nothing in them.
        using var folder = new TempDirectory();
        var settings = TestSettings.For(folder.Folder);
        Directory.CreateDirectory(settings.DataDirectory);
        var path = Path.Combine(settings.DataDirectory, "instructions.json");
        await File.WriteAllTextAsync(path, """{ "instructions": [ { "id": "old00001", "text": "Floor heat on at 06:30", "status": "ready" } ] }""");

        var store = new InstructionStore(settings);
        var loaded = Assert.Single(await store.ListAsync());

        Assert.Equal("Floor heat on at 06:30", loaded.Text);
        Assert.Null(loaded.Adjustment);
        Assert.Empty(loaded.Assumptions);
    }
}
