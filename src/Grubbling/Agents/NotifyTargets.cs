namespace Grubbling.Agents;

// The notify services an agent may send to. Home Assistant names them notify.<name>, such as notify.mobile_app_pixel.
// Only these are ever called by the notify tool, so no other service can be reached through it.
public static class NotifyTargets
{
    public const string Domain = "notify";

    const string Prefix = Domain + ".";

    public static bool IsTarget(string target)
    {
        return target.StartsWith(Prefix, StringComparison.Ordinal) && target.Length > Prefix.Length;
    }

    // The part after "notify.", which is the service name Home Assistant calls.
    public static string ServiceOf(string target)
    {
        return target[Prefix.Length..];
    }
}
