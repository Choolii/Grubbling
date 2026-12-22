namespace Grubbling.HomeAssistant;

// When the event socket last came up, or null while it is down. A time rule that ran while the socket was down was never
// seen, so the missed-run check needs to know the socket was up for the whole time before a deadline. Singleton: the
// executor writes it and the check reads it.
public sealed class SocketHealth
{
    readonly object gate = new();
    DateTimeOffset? upSince;

    public DateTimeOffset? UpSince
    {
        get
        {
            lock (gate)
            {
                return upSince;
            }
        }
    }

    // Called once the subscriptions are confirmed, before any event is read.
    public void MarkUp(DateTimeOffset nowUtc)
    {
        lock (gate)
        {
            upSince = nowUtc;
        }
    }

    // Called when the connection ends. Events are lost from then until the next MarkUp.
    public void MarkDown()
    {
        lock (gate)
        {
            upSince = null;
        }
    }
}
