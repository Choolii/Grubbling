using Grubbling.Rules;

namespace Grubbling.Web;

// One instruction as the list and the instruction page read it. The stored conversation is not sent as it is. The page
// gets the questions and answers only (see FollowUpLines), and the store's own bookkeeping stays on the server.
public sealed record InstructionView(
    string Id,
    string Text,
    string Status,
    bool PreviewOnly,
    bool GlobalDryRun,
    string? Summary,
    string? DraftedBy,
    bool IsLimit,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc,
    DateTimeOffset? ActivatedUtc,
    List<string> Questions,
    List<ConversationLine> ConversationLines,
    List<string> Assumptions,
    Rule? Rule,
    Goal? Goal,
    Adjustment? Adjustment,
    string AutomationId,
    string? AutomationFlag,
    string? AutomationError,
    List<string> Problems,
    List<string> Warnings,
    List<SameDevice> SameDevice)
{
    public static InstructionView Of(Instruction instruction, bool globalDryRun)
    {
        return new InstructionView(
            Id: instruction.Id,
            Text: instruction.Text,
            Status: instruction.Status,
            PreviewOnly: instruction.PreviewOnly,
            GlobalDryRun: globalDryRun,
            Summary: instruction.Summary,
            DraftedBy: instruction.DraftedBy,
            IsLimit: instruction.IsLimit,
            CreatedUtc: instruction.CreatedUtc,
            UpdatedUtc: instruction.UpdatedUtc,
            ActivatedUtc: instruction.ActivatedUtc,
            Questions: instruction.Questions,
            ConversationLines: FollowUpLines.Of(instruction),
            Assumptions: instruction.Assumptions,
            Rule: instruction.Rule,
            Goal: instruction.Goal,
            Adjustment: instruction.Adjustment,
            AutomationId: instruction.AutomationId,
            AutomationFlag: instruction.AutomationFlag,
            AutomationError: instruction.AutomationError,
            Problems: instruction.Problems,
            Warnings: instruction.Warnings,
            SameDevice: instruction.SameDevice);
    }
}
