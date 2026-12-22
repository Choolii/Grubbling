namespace Grubbling.Switches;

// What turned a device on or off. Kind is one of SwitchCauseKinds. Name says which automation or rule, when there is one.
// InstructionId is set only when the automation is a Grubbling rule, so a limit can be told from other rules.
public sealed record SwitchCause(string Kind, string? Name, string? InstructionId);

public static class SwitchCauseKinds
{
    // A Home Assistant automation ran the change. A Grubbling rule is one too, with its InstructionId set.
    public const string Automation = "automation";

    // Grubbling itself called the service (see OverrideTracker.IsOwnCall).
    public const string Grubbling = "grubbling";

    // A person in Home Assistant did it, so the change has a user id.
    public const string Person = "person";

    // Nothing set. The device changed on its own, or something outside Home Assistant did.
    public const string Device = "device";
}
