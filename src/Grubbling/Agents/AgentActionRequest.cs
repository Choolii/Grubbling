using System.Text.Json;

namespace Grubbling.Agents;

// One action an agent wants that the user must approve first (see AgentActionAsker). Stored in agent-actions.json.
// A call to a device names the device in EntityId. A pause or a resume names an instruction in InstructionId instead.
public sealed class AgentActionRequest
{
    // Short, like an agent's id, so it is easy to read and to name in a URL.
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    public string AgentId { get; set; } = string.Empty;

    public string RunId { get; set; } = string.Empty;

    // The device the call is for. Null for a pause or a resume.
    public string? EntityId { get; set; }

    // Written as domain.service, such as climate.set_temperature, or as one of AgentActionServices for a pause or a resume.
    public string Service { get; set; } = string.Empty;

    // The instruction a pause or a resume is for. Null for a device call.
    public string? InstructionId { get; set; }

    // The data of the call, such as the temperature. Null when the call takes none.
    public Dictionary<string, JsonElement>? Data { get; set; }

    // The agent's reason, one sentence. The user reads it in the notification and on the Home page.
    public string Reason { get; set; } = string.Empty;

    public DateTimeOffset CreatedUtc { get; set; }

    public DateTimeOffset ExpiresUtc { get; set; }

    // One of AgentActionStatus.
    public string Status { get; set; } = AgentActionStatus.Pending;

    // A request whose time is up counts as expired, even before the minute pass has marked it.
    public string StatusAt(DateTimeOffset now)
    {
        return Status == AgentActionStatus.Pending && ExpiresUtc <= now ? AgentActionStatus.Expired : Status;
    }

    // What happened when the user approved it: the line the log kept, or the reason nothing was done. Null until then.
    public string? Outcome { get; set; }

    public DateTimeOffset? AnsweredUtc { get; set; }

    // For a change from the chat with Grubbling only: what the card says, and what tells whether it still holds (see
    // ChatChangeDescriber). Service is then the name of the MCP tool, and Data holds its arguments.
    public string? Title { get; set; }

    public string? Details { get; set; }

    public string? Fingerprint { get; set; }

    // When the outcome was known. Null until then.
    public DateTimeOffset? FinishedUtc { get; set; }

    // The days of history a purge keeps, for a purge request only. Null for every other request.
    public int? KeepDays { get; set; }
}

public static class AgentActionStatus
{
    // Waiting for the user.
    public const string Pending = "pending";

    // The user approved it. The outcome says what happened after that.
    public const string Approved = "approved";

    public const string Rejected = "rejected";

    // The user did not answer in time, so nothing runs.
    public const string Expired = "expired";
}

// The services a pause and a resume request name. They are not Home Assistant services, so no domain is called for them.
public static class AgentActionServices
{
    public const string PauseInstruction = "grubbling.pause_instruction";

    public const string ResumeInstruction = "grubbling.resume_instruction";

    // Disables an entity in Home Assistant's registry, so it stops writing history. The request names it in EntityId.
    public const string DisableEntity = "grubbling.disable_entity";

    // Clears the history of an entity older than KeepDays. The request names it in EntityId. Home Assistant's recorder does it.
    public const string PurgeHistory = "grubbling.purge_history";
}
