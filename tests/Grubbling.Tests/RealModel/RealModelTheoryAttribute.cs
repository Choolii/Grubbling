using Xunit;

namespace Grubbling.Tests.RealModel;

// A test that asks a real AI model. It is skipped unless the environment names one, so a normal test run costs nothing and
// needs no key.
public sealed class RealModelTheoryAttribute : TheoryAttribute
{
    public const string UrlName = "GRUBBLING_CHECK_URL";
    public const string ModelName = "GRUBBLING_CHECK_MODEL";
    public const string KeyName = "GRUBBLING_CHECK_KEY";

    public RealModelTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(UrlName))
            || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ModelName)))
        {
            Skip = $"Set {UrlName} and {ModelName} to check the drafting with a real model.";
        }
    }
}
