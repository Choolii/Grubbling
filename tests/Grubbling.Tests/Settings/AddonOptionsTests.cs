using Microsoft.Extensions.Logging;
using Grubbling.Settings;
using Xunit;

namespace Grubbling.Tests.Settings;

public sealed class AddonOptionsTests
{
    [Fact]
    public void ParseLogLevel_ReadsLogLevel()
    {
        var level = AddonOptions.ParseLogLevel("{\"log_level\":\"Debug\"}", "options.json");

        Assert.Equal(LogLevel.Debug, level);
    }

    [Fact]
    public void ParseLogLevel_DefaultsToInformation_WhenOptionIsMissing()
    {
        var level = AddonOptions.ParseLogLevel("{}", "options.json");

        Assert.Equal(LogLevel.Information, level);
    }

    [Fact]
    public void ParseLogLevel_Throws_ForUnknownLevel_NamingTheFile()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => AddonOptions.ParseLogLevel("{\"log_level\":\"loud\"}", "options.json"));

        Assert.Contains("loud", error.Message);
        Assert.Contains("options.json", error.Message);
    }

    [Fact]
    public void ParseLogLevel_Throws_ForNumericLevelThatIsNotDefined()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => AddonOptions.ParseLogLevel("{\"log_level\":\"42\"}", "options.json"));

        Assert.Contains("options.json", error.Message);
    }

    [Fact]
    public void ParseLogLevel_Throws_WhenJsonIsBroken_NamingTheFile()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => AddonOptions.ParseLogLevel("{not json", "options.json"));

        Assert.Contains("options.json", error.Message);
    }

    [Fact]
    public void ReadLogLevel_ReadsOptionsFile()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{\"log_level\":\"Warning\"}");

            var level = AddonOptions.ReadLogLevel(path);

            Assert.Equal(LogLevel.Warning, level);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadLogLevel_DefaultsToInformation_WhenFileIsMissing()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");

        var level = AddonOptions.ReadLogLevel(path);

        Assert.Equal(LogLevel.Information, level);
    }

    [Fact]
    public void ParseDryRunOption_ReadsFalse()
    {
        var settings = new GrubblingSettings();

        AddonOptions.ParseDryRunOption(settings, "{\"dry_run\":false}", "options.json");

        Assert.False(settings.DryRun);
    }

    [Fact]
    public void ParseDryRunOption_KeepsDryRunOn_WhenOptionIsMissingOrNull()
    {
        var missing = new GrubblingSettings();
        var nulled = new GrubblingSettings();

        AddonOptions.ParseDryRunOption(missing, "{}", "options.json");
        AddonOptions.ParseDryRunOption(nulled, "{\"dry_run\":null}", "options.json");

        Assert.True(missing.DryRun);
        Assert.True(nulled.DryRun);
    }

    [Theory]
    [InlineData("{\"dry_run\":\"false\"}")]
    [InlineData("{\"dry_run\":0}")]
    public void ParseDryRunOption_Throws_WhenValueIsNotABoolean_NamingTheOption(string json)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => AddonOptions.ParseDryRunOption(new GrubblingSettings(), json, "options.json"));

        Assert.Contains("dry_run", error.Message);
        Assert.Contains("options.json", error.Message);
    }

    [Fact]
    public void ApplyDryRunOption_ReadsOptionsFile()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{\"dry_run\":false}");
            var settings = new GrubblingSettings();

            AddonOptions.ApplyDryRunOption(settings, path);

            Assert.False(settings.DryRun);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ApplyDryRunOption_KeepsDryRunOn_WhenFileIsMissing()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        var settings = new GrubblingSettings();

        AddonOptions.ApplyDryRunOption(settings, path);

        Assert.True(settings.DryRun);
    }

}
