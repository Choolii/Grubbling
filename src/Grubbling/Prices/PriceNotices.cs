namespace Grubbling.Prices;

// The memory of the price reading: the days on which a re-learn was tried and a warning was written, and the notice the
// Today page shows. Kept in RAM. A restart forgets it, so a day may get one more try or one more warning. That is acceptable.
public sealed class PriceNotices
{
    readonly object gate = new();

    // A sensor attribute that comes and goes during the day could ask for a learn on every pass. Each new name is tried
    // only once, and there are at most this many tries for tomorrow's prices a day, so the AI cost stays small.
    const int MaxTomorrowTriesPerDay = 3;

    DateOnly? triedLearningOn;
    DateOnly? warnedOn;
    PriceNotice? current;

    readonly HashSet<string> triedNames = [];
    DateOnly? tomorrowTriesOn;
    int tomorrowTries;

    // True the first time a day is asked for, and false after that. A re-learn is tried at most once a day.
    public bool TryMarkLearning(DateOnly day)
    {
        lock (gate)
        {
            if (triedLearningOn == day)
            {
                return false;
            }

            triedLearningOn = day;
            return true;
        }
    }

    // True when learning for tomorrow's prices may be tried with these new attribute names: the day still has a try
    // left, and at least one of the names was not tried before. The names are remembered only when a try is made.
    public bool TryMarkTomorrowLearning(DateOnly day, IReadOnlyCollection<string> newNames)
    {
        lock (gate)
        {
            if (tomorrowTriesOn != day)
            {
                tomorrowTriesOn = day;
                tomorrowTries = 0;
            }

            if (tomorrowTries >= MaxTomorrowTriesPerDay)
            {
                return false;
            }

            if (newNames.All(triedNames.Contains))
            {
                return false;
            }

            triedNames.UnionWith(newNames);
            tomorrowTries++;
            return true;
        }
    }

    // True the first time a day is asked for, and false after that. The warning is written once a day.
    public bool TryMarkWarning(DateOnly day)
    {
        lock (gate)
        {
            if (warnedOn == day)
            {
                return false;
            }

            warnedOn = day;
            return true;
        }
    }

    // Replaces the notice on the Today page. The tint is "success" or "warning", the chip colours.
    public void Show(string text, string tint)
    {
        lock (gate)
        {
            current = new PriceNotice(Guid.NewGuid().ToString("N")[..8], text, tint);
        }
    }

    // Takes the warning away once the prices read fine again. A success notice is left alone.
    public void ClearWarning()
    {
        lock (gate)
        {
            if (current?.Tint == "warning")
            {
                current = null;
            }
        }
    }

    // Removes the notice when it is the one the user dismissed. A newer notice stays.
    public void Dismiss(string id)
    {
        lock (gate)
        {
            if (current?.Id == id)
            {
                current = null;
            }
        }
    }

    public PriceNotice? Current
    {
        get
        {
            lock (gate)
            {
                return current;
            }
        }
    }
}

// One notice on the Today page. Id is what the dismiss button sends back.
public sealed record PriceNotice(string Id, string Text, string Tint);
