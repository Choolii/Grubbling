using Grubbling.Llm;
using Xunit;

namespace Grubbling.Tests.Llm;

public sealed class ModelRulesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RequireValid_Refuses_ABlankModelName(string? model)
    {
        var error = Assert.Throws<ProviderInputException>(() => ModelRules.RequireValid(new ModelForm(model, null, null, null)));

        Assert.Contains("Model is empty", error.Message);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(2.5)]
    public void RequireValid_Refuses_ATemperatureOutsideZeroToTwo(double temperature)
    {
        var error = Assert.Throws<ProviderInputException>(() => ModelRules.RequireValid(new ModelForm("model", temperature, null, null)));

        Assert.Contains("Temperature must be between 0 and 2", error.Message);
    }

    [Theory]
    [InlineData("extreme")]
    [InlineData("HIGH")]
    public void RequireValid_Refuses_AnUnknownReasoningLevel(string effort)
    {
        var error = Assert.Throws<ProviderInputException>(() => ModelRules.RequireValid(new ModelForm("model", null, effort, null)));

        Assert.Contains("Reasoning level must be", error.Message);
    }

    [Theory]
    [InlineData("fast")]
    [InlineData("standard")]
    public void RequireValid_Refuses_AnUnknownSpeed(string speed)
    {
        var error = Assert.Throws<ProviderInputException>(() => ModelRules.RequireValid(new ModelForm("model", null, null, speed)));

        Assert.Contains("Speed must be priority or flex", error.Message);
    }

    [Theory]
    [InlineData("minimal")]
    [InlineData("low")]
    [InlineData("medium")]
    [InlineData("high")]
    public void RequireValid_Accepts_EachReasoningLevelThePanelOffers(string effort)
    {
        Assert.Null(Record.Exception(() => ModelRules.RequireValid(new ModelForm("model", 1.0, effort, null))));
    }

    [Theory]
    [InlineData("priority")]
    [InlineData("flex")]
    public void RequireValid_Accepts_EachSpeedThePanelOffers(string speed)
    {
        Assert.Null(Record.Exception(() => ModelRules.RequireValid(new ModelForm("model", 1.0, null, speed))));
    }

    [Fact]
    public void RequireValid_Refuses_ANegativePriceIn()
    {
        var error = Assert.Throws<ProviderInputException>(() => ModelRules.RequireValid(new ModelForm("model", null, null, null, PriceIn: -1m)));

        Assert.Contains("Price in cannot be below zero", error.Message);
    }

    [Fact]
    public void RequireValid_Refuses_ANegativePriceOut()
    {
        var error = Assert.Throws<ProviderInputException>(() => ModelRules.RequireValid(new ModelForm("model", null, null, null, PriceOut: -0.5m)));

        Assert.Contains("Price out cannot be below zero", error.Message);
    }

    [Fact]
    public void RequireValid_Accepts_TheDefaults_WhenNothingIsChosen()
    {
        Assert.Null(Record.Exception(() => ModelRules.RequireValid(new ModelForm("model", null, null, null))));
        Assert.Null(Record.Exception(() => ModelRules.RequireValid(new ModelForm("model", null, "", ""))));
    }
}
