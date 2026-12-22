using Grubbling.Inventory;
using Xunit;

namespace Grubbling.Tests.Inventory;

// The prompt is compiled in, and it asks for the parts the reader reads. A missing part would make every answer fail.
public sealed class InventoryPromptTests
{
    [Fact]
    public void Prompt_IsEmbedded_InTheBuild()
    {
        using var stream = typeof(InventoryWriter).Assembly.GetManifestResourceStream("Grubbling.Inventory.md");

        Assert.NotNull(stream);
    }

    [Theory]
    [InlineData("\"groups\"")]
    [InlineData("mainEntityId")]
    [InlineData("\"suggestion\"")]
    [InlineData("\"concerns\"")]
    [InlineData("\"questions\"")]
    [InlineData("\"reason\"")]
    [InlineData("canShift")]
    [InlineData("powerKw")]
    [InlineData("isProtected")]
    [InlineData("Answer with ONLY this JSON object")]
    public void Prompt_AsksForWhatTheReaderReads(string text)
    {
        Assert.Contains(text, EmbeddedPrompt());
    }

    static string EmbeddedPrompt()
    {
        using var stream = typeof(InventoryWriter).Assembly.GetManifestResourceStream("Grubbling.Inventory.md")
            ?? throw new InvalidOperationException("The inventory prompt is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
