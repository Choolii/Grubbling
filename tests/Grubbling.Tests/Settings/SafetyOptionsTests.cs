using Grubbling.Settings;
using Xunit;

namespace Grubbling.Tests.Settings;

public sealed class SafetyOptionsTests
{
    [Fact]
    public void WithoutTheOptions_OnlyIngressGetsIn_AndNothingElseIsSet()
    {
        var settings = InAddon();

        SafetyOptions.Parse(settings, "{}", "options.json");

        Assert.True(settings.OnlyIngress);
        Assert.Null(settings.AiDailyLimit);
        Assert.Null(settings.ProblemNotifyService);
    }

    [Fact]
    public void TheOptions_AreRead()
    {
        var settings = InAddon();

        SafetyOptions.Parse(settings, """{"direct_api":true,"ai_daily_limit":2.5,"problem_notify_service":" notify.mobile_app_pixel "}""", "options.json");

        Assert.False(settings.OnlyIngress);
        Assert.Equal(2.5m, settings.AiDailyLimit);
        Assert.Equal("notify.mobile_app_pixel", settings.ProblemNotifyService);
    }

    [Theory]
    [InlineData("""{"direct_api":"false"}""", "direct_api")]
    [InlineData("""{"ai_daily_limit":0}""", "ai_daily_limit")]
    [InlineData("""{"ai_daily_limit":"5"}""", "ai_daily_limit")]
    [InlineData("""{"problem_notify_service":"light.turn_on"}""", "problem_notify_service")]
    public void AWrongValue_StopsTheStart_AndNamesTheOption(string json, string option)
    {
        var error = Assert.Throws<InvalidOperationException>(() => SafetyOptions.Parse(InAddon(), json, "options.json"));

        Assert.Contains(option, error.Message);
        Assert.Contains("options.json", error.Message);
    }

    static GrubblingSettings InAddon()
    {
        var settings = new GrubblingSettings();
        AddonOptions.ApplySupervisorConnection(settings, "supervisor-token");
        return settings;
    }
}
