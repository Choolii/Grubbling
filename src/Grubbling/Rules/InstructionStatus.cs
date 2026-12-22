namespace Grubbling.Rules;

// Where an instruction stands. Only ready and active instructions may change devices.
public static class InstructionStatus
{
    // Grubbling still has questions for the user.
    public const string NeedsInfo = "needs_info";

    // The draft failed validation. The problems say why.
    public const string Invalid = "invalid";

    // Valid, and waiting for the user to switch it on.
    public const string Ready = "ready";

    public const string Active = "active";

    public const string Paused = "paused";
}
