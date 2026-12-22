using Microsoft.Extensions.Configuration;
using Grubbling.Settings;
using Xunit;

namespace Grubbling.Tests.Settings;

public sealed class GrubblingSettingsTests
{
    [Fact]
    public void Load_ReadsAppSettingsSection()
    {
        var configuration = BuildConfiguration(
            ("Grubbling:HomeAssistantUrl", "http://ha.local:8123"),
            ("Grubbling:HomeAssistantToken", "from-appsettings"));

        var settings = GrubblingSettings.Load(configuration);

        Assert.Equal("http://ha.local:8123", settings.HomeAssistantUrl);
        Assert.Equal("from-appsettings", settings.HomeAssistantToken);
    }

    [Fact]
    public void Load_EnvironmentValueOverridesAppSettings()
    {
        // Later sources win, the same way environment variables sit after appsettings.json.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Grubbling:HomeAssistantToken"] = "from-appsettings"
            })
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Grubbling:HomeAssistantToken"] = "from-env"
            })
            .Build();

        var settings = GrubblingSettings.Load(configuration);

        Assert.Equal("from-env", settings.HomeAssistantToken);
    }

    [Fact]
    public void Load_SupervisorTokenOverridesConfiguredConnection()
    {
        var configuration = BuildConfiguration(
            ("Grubbling:HomeAssistantUrl", "http://ha.local:8123"),
            ("Grubbling:HomeAssistantToken", "from-appsettings"),
            ("SUPERVISOR_TOKEN", "supervisor-token"));

        var settings = GrubblingSettings.Load(configuration);

        Assert.Equal("http://supervisor/core", settings.HomeAssistantUrl);
        Assert.Equal("supervisor-token", settings.HomeAssistantToken);
    }

    [Fact]
    public void Load_DataDirectoryDefaultsToLocalFolder()
    {
        var settings = GrubblingSettings.Load(BuildConfiguration());

        Assert.Equal("data", settings.DataDirectory);
    }

    [Fact]
    public void Load_SupervisorTokenUsesAddonDataFolder()
    {
        var configuration = BuildConfiguration(("SUPERVISOR_TOKEN", "supervisor-token"));

        var settings = GrubblingSettings.Load(configuration);

        Assert.Equal("/data", settings.DataDirectory);
    }

    [Fact]
    public void Load_ReadsLlmSettings()
    {
        var configuration = BuildConfiguration(
            ("Grubbling:LlmBaseUrl", "http://localhost:11434/v1"),
            ("Grubbling:LlmApiKey", "llm-test-key"),
            ("Grubbling:LlmModel", "llama-test"));

        var settings = GrubblingSettings.Load(configuration);

        Assert.Equal("http://localhost:11434/v1", settings.LlmBaseUrl);
        Assert.Equal("llm-test-key", settings.LlmApiKey);
        Assert.Equal("llama-test", settings.LlmModel);
    }

    [Fact]
    public void Load_LlmIsBlank_WhenNotSet()
    {
        // Nothing is seeded unless the configuration names an AI on purpose.
        var settings = GrubblingSettings.Load(BuildConfiguration());

        Assert.Equal(string.Empty, settings.LlmBaseUrl);
        Assert.Equal(string.Empty, settings.LlmApiKey);
        Assert.Equal(string.Empty, settings.LlmModel);
    }

    [Fact]
    public void DryRun_IsOn_ByDefault()
    {
        Assert.True(new GrubblingSettings().DryRun);
        Assert.True(GrubblingSettings.Load(BuildConfiguration()).DryRun);
    }

    [Fact]
    public void ExecutorEnabled_IsOn_ByDefault()
    {
        Assert.True(new GrubblingSettings().ExecutorEnabled);
        Assert.True(GrubblingSettings.Load(BuildConfiguration()).ExecutorEnabled);
    }

    [Fact]
    public void Load_ReadsDryRunFromConfiguration()
    {
        var settings = GrubblingSettings.Load(BuildConfiguration(("Grubbling:DryRun", "false")));

        Assert.False(settings.DryRun);
    }

    static IConfiguration BuildConfiguration(params (string Key, string Value)[] values)
    {
        var data = values.ToDictionary(item => item.Key, item => (string?)item.Value);

        return new ConfigurationBuilder()
            .AddInMemoryCollection(data)
            .Build();
    }
}
