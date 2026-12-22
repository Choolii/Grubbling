using System.Text.Json.Serialization;
using Grubbling.Automations;
using Grubbling.Llm;

namespace Grubbling.Rules;

// One instruction the user wrote, and what Grubbling made of it. Stored in instructions.json.
public sealed class Instruction
{
    // Short, so it is easy to read and to name in a URL.
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];

    // The user's words, kept as typed.
    public string Text { get; set; } = string.Empty;

    public string Status { get; set; } = InstructionStatus.NeedsInfo;

    // Kept through pause and resume. Only going live clears it.
    public bool PreviewOnly { get; set; }

    // Questions Grubbling asked that the user has not answered yet.
    public List<string> Questions { get; set; } = [];

    // The questions and answers so far. The system prompt is not stored, because it is sent with every request.
    public List<ChatMessage> Conversation { get; set; } = [];

    public string? Summary { get; set; }

    // Which AI drafted it, such as "OpenAI mini · gpt-5-mini". A snapshot of the name and model, so it still reads
    // right after that provider is deleted. Null for instructions made before providers existed.
    public string? DraftedBy { get; set; }

    // The model that drafted it. Answers and redrafts use it again while it exists, so the same AI is compared.
    // Null for instructions made before this was kept. The name is ProviderId for the files written before models
    // existed. Since then it holds a model id, which is the id of an AiModel in providers.json.
    public string? ProviderId { get; set; }

    public Rule? Rule { get; set; }

    public Goal? Goal { get; set; }

    public Adjustment? Adjustment { get; set; }

    // A scheduled AI judgment. Its lifecycle is the same as other instructions.
    public AiDecision? AiDecision { get; set; }

    // What the AI took from the home instead of asking, such as "Back to the setting the heat pump has when a change starts
    // (21 °C now)". Shown on the card for every kind, so the user can see what was assumed.
    public List<string> Assumptions { get; set; } = [];

    // A limit turns a device off after a set time on. Worked out from the rule, so it has no field of its own.
    public bool IsLimit => RuleLimit.Of(Rule) is not null;

    // The Home Assistant automation that runs a rule. Its id follows from the instruction id, so it is never stored.
    public string AutomationId => AutomationBuilder.IdFor(Id);

    // A stable hash of the automation as Grubbling last wrote it. Null when no automation was written (see AutomationFingerprint).
    // Kept here rather than in a second file, so it is saved with the instruction and deleted with it.
    public string? AutomationFingerprint { get; set; }

    // Set when someone changed or deleted the automation in Home Assistant. Grubbling then leaves it alone (see AutomationFlags).
    public string? AutomationFlag { get; set; }

    // Why the automation could not be written the last time. Null when it was written, or when there is no rule.
    public string? AutomationError { get; set; }

    // Problems block activation. Warnings are shown but do not block it.
    public List<string> Problems { get; set; } = [];

    public List<string> Warnings { get; set; } = [];

    // The other live instructions that change the same devices. Worked out when the instruction is read, never stored.
    [JsonIgnore]
    public List<SameDevice> SameDevice { get; set; } = [];

    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedUtc { get; set; }

    // When the instruction was last switched on. A goal's checks start here, because the goal was not running before.
    // Null for instructions switched on before this was kept. The checks then use UpdatedUtc instead (see GoalCheckRunner).
    public DateTimeOffset? ActivatedUtc { get; set; }

    // Counts every save. The store refuses a save whose version is not the stored one, so two requests cannot
    // silently overwrite each other. The version an instruction carries is the one it was loaded with.
    public int Version { get; set; }
}
