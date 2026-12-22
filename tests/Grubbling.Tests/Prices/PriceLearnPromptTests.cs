using Grubbling.Prices;
using Xunit;

namespace Grubbling.Tests.Prices;

// The prompt teaches the three shapes, not the integrations. A name of an integration, a service or an attribute in the
// prompt would turn learning back into a crib sheet.
public sealed class PriceLearnPromptTests
{
    [Theory]
    [InlineData("nordpool")]
    [InlineData("nord pool")]
    [InlineData("entso")]
    [InlineData("amber")]
    [InlineData("energi")]
    [InlineData("pvpc")]
    [InlineData("tibber")]
    [InlineData("octopus")]
    [InlineData("hacs")]
    [InlineData("raw_today")]
    [InlineData("raw_tomorrow")]
    [InlineData("prices_today")]
    [InlineData("per_kwh")]
    [InlineData("get_prices_for_date")]
    public void Prompt_NamesNoIntegrationServiceOrAttribute(string name)
    {
        Assert.DoesNotContain(name, PriceRecipeLearner.Prompt.Value, StringComparison.OrdinalIgnoreCase);
    }
}
