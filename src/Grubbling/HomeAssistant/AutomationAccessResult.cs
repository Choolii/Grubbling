namespace Grubbling.HomeAssistant;

// The answer to the access check. Step names the part that failed: "write", "read" or "delete".
public sealed record AutomationAccessResult(bool Ok, string? Step, string? Error)
{
    public static AutomationAccessResult Passed { get; } = new(true, null, null);

    public static AutomationAccessResult Failed(string step, string error)
    {
        return new AutomationAccessResult(false, step, error);
    }
}
