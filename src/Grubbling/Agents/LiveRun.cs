namespace Grubbling.Agents;

// What a chat run is doing right now: what the model writes and each tool it uses, in order. The chat page reads it while
// the run goes. It is kept in memory only. The run writes it on one thread while the page reads it on another, so there is a lock.
public sealed class LiveRun
{
    // The page shows the arguments in short, so a long text is cut.
    public const int ArgumentLimit = 200;

    readonly List<LiveItem> items = [];

    readonly CancellationTokenSource stop = new();

    readonly object gate = new();

    // True while the model writes a text, so the next piece is added to it.
    bool textIsOpen;

    // Cancelled when the user presses Stop.
    public CancellationToken StopToken => stop.Token;

    public bool StopAsked => stop.IsCancellationRequested;

    public void Stop()
    {
        stop.Cancel();
    }

    public List<LiveItem> Items()
    {
        lock (gate)
        {
            return items.ToList();
        }
    }

    // The next piece of the text the model is writing.
    public void AddText(string piece)
    {
        lock (gate)
        {
            if (!textIsOpen)
            {
                items.Add(LiveItem.OfText(piece));
                textIsOpen = true;
                return;
            }

            items[^1] = LiveItem.OfText(items[^1].Text + piece);
        }
    }

    // The model has written its turn. The whole text replaces the pieces, since a server that cannot stream sends no pieces.
    public void EndText(string? text)
    {
        lock (gate)
        {
            if (textIsOpen)
            {
                items.RemoveAt(items.Count - 1);
                textIsOpen = false;
            }

            if (!string.IsNullOrWhiteSpace(text))
            {
                items.Add(LiveItem.OfText(text));
            }
        }
    }

    public void StartStep(string tool, string arguments)
    {
        lock (gate)
        {
            items.Add(LiveItem.OfStep(tool, AgentFormat.Cut(arguments, ArgumentLimit)));
        }
    }

    public void EndStep(bool failed = false)
    {
        lock (gate)
        {
            items[^1] = items[^1] with { Done = true, Failed = failed };
        }
    }

    // The text the model was writing when the user stopped it. Empty when it was not writing.
    public string UnfinishedText()
    {
        lock (gate)
        {
            return textIsOpen ? items[^1].Text ?? string.Empty : string.Empty;
        }
    }
}

// One line of a live run: a text, or a tool with its arguments. A step is done when the tool has answered,
// and failed when the answer is an error.
public sealed record LiveItem(string? Text, string? Tool, string? Arguments, bool Done, bool Failed = false)
{
    public static LiveItem OfText(string text)
    {
        return new LiveItem(text, null, null, false);
    }

    public static LiveItem OfStep(string tool, string arguments)
    {
        return new LiveItem(null, tool, arguments, false);
    }
}
