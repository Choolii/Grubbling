using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.Rules;

namespace Grubbling.Attention;

// Builds what the Home page asks the user to look at. Only reads. Transient.
public sealed class AttentionBuilder(
    ActionLog log,
    AttentionStore seen,
    InstructionStore instructions,
    AgentStore agents,
    AgentMessageStore messages,
    TimeProvider timeProvider)
{
    // Older problems are in the log and in yesterday's review, so the card keeps to the last day.
    static readonly TimeSpan ProblemWindow = TimeSpan.FromHours(24);

    const int MaxProblems = 10;

    // The log is read from its newest end. A day of a busy home fits well inside this.
    const int LogRead = 500;

    public async Task<AttentionView> BuildAsync(CancellationToken ct)
    {
        var problems = await ProblemsAsync(ct);
        var questions = new List<AttentionQuestion>();
        questions.AddRange(await InstructionQuestionsAsync(ct));
        questions.AddRange(await ReplacedQuestionsAsync(ct));
        questions.AddRange(await AgentQuestionsAsync(ct));

        return new AttentionView(problems, questions);
    }

    async Task<List<AttentionProblem>> ProblemsAsync(CancellationToken ct)
    {
        var since = timeProvider.GetUtcNow() - ProblemWindow;
        var seenUtc = await seen.SeenUtcAsync(ct);
        if (seenUtc > since)
        {
            since = seenUtc.Value;
        }

        var entries = await log.ListAsync(LogRead, ct);
        return entries
            .Where(entry => entry.Kind is LogKinds.Warning or LogKinds.Failed)
            .Where(entry => entry.TimeUtc > since)
            .OrderByDescending(entry => entry.TimeUtc)
            .Take(MaxProblems)
            .Select(entry => new AttentionProblem(entry.TimeUtc, entry.Kind, entry.Message, entry.InstructionId, entry.EntityId))
            .ToList();
    }

    // An instruction the drafter could not finish without an answer from the user.
    async Task<List<AttentionQuestion>> InstructionQuestionsAsync(CancellationToken ct)
    {
        var waiting = (await instructions.ListAsync(ct))
            .Where(instruction => instruction.Status == InstructionStatus.NeedsInfo);

        var questions = new List<AttentionQuestion>();
        foreach (var instruction in waiting)
        {
            var title = instruction.Summary ?? instruction.Text;
            var text = instruction.Questions.FirstOrDefault() ?? "The instruction waits for your answer.";
            var link = $"#instructions/all/{Uri.EscapeDataString(instruction.Id)}";
            questions.Add(new AttentionQuestion("instruction", title, text, link));
        }

        return questions;
    }

    // An active instruction that does nothing, because a newer one has its device. The user must pick one.
    async Task<List<AttentionQuestion>> ReplacedQuestionsAsync(CancellationToken ct)
    {
        var questions = new List<AttentionQuestion>();
        foreach (var (instruction, by) in ActiveAdjustments.Replaced(await instructions.ListAsync(ct)))
        {
            var title = instruction.Summary ?? instruction.Text;
            var text = $"It does nothing now, because \"{by.Summary ?? by.Text}\" is newer and changes the same device. Pause one of them.";
            questions.Add(new AttentionQuestion("instruction", title, text, $"#instructions/all/{Uri.EscapeDataString(instruction.Id)}"));
        }

        return questions;
    }

    // A question an agent asked with ask_user that the user has not written back to since.
    async Task<List<AttentionQuestion>> AgentQuestionsAsync(CancellationToken ct)
    {
        var questions = new List<AttentionQuestion>();
        foreach (var agent in await agents.ListAsync(ct))
        {
            var question = UnansweredQuestion(await messages.ListAsync(agent.Id, ct));
            if (question is not null)
            {
                var link = $"#messages/{Uri.EscapeDataString(agent.Id)}";
                questions.Add(new AttentionQuestion("agent", agent.Name, question.Text, link));
            }
        }

        return questions;
    }

    // The messages come oldest first. A question counts until the user writes anything after it, or starts a
    // new conversation.
    static AgentMessage? UnansweredQuestion(List<AgentMessage> chat)
    {
        AgentMessage? open = null;
        foreach (var message in chat)
        {
            if (message.IsQuestion)
            {
                open = message;
            }
            else if (message.From != AgentMessageFrom.Agent)
            {
                open = null;
            }
        }

        return open;
    }
}
