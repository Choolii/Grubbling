namespace Grubbling.Tests.Fakes;

// A clock that always says the same time, so tests about "now" do not depend on when they run.
public sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow()
    {
        return utcNow;
    }
}
