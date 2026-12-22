namespace Grubbling.Automations;

// Why Grubbling leaves an automation alone. The card shows the flag with two buttons, and Grubbling does not overwrite the
// automation while a flag is set. Stored in Instruction.AutomationFlag.
public static class AutomationFlags
{
    // Someone changed the automation in Home Assistant.
    public const string Changed = "changed";

    // Someone deleted the automation in Home Assistant.
    public const string Deleted = "deleted";
}
