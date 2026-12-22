namespace Grubbling.Rules;

// What the checks found. Problems block activation. Warnings only tell the user what to look at.
public sealed class Findings
{
    public List<string> Problems { get; } = [];

    public List<string> Warnings { get; } = [];

    public void AddProblem(string message)
    {
        AddOnce(Problems, message);
    }

    public void AddWarning(string message)
    {
        AddOnce(Warnings, message);
    }

    // Two checks can hit the same mistake, such as a missing device used twice. The user reads each message once.
    static void AddOnce(List<string> messages, string message)
    {
        if (messages.Contains(message))
        {
            return;
        }

        messages.Add(message);
    }
}
