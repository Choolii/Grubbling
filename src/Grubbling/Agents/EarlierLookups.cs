using System.Text.Json;
using Grubbling.Llm;

namespace Grubbling.Agents;

// What the agent looked up when it answered earlier messages in the chat, as the tool calls and answers the model saw.
// So a follow-up question does not start from nothing. The answers go in as tool answers and not in the system prompt,
// since they hold text from the home, which is not an instruction.
public static class EarlierLookups
{
    // The newest chat runs that are remembered.
    public const int RunLimit = 3;

    // The most text the earlier answers may take together. The newest are kept.
    public const int TextLimit = 24000;

    // The runs come newest first, as the store lists them. The messages come oldest first.
    public static List<ToolChatMessage> Messages(IEnumerable<AgentRun> runs, TimeZoneInfo zone)
    {
        var chosen = runs
            .Where(run => AgentChatRuns.IsChat(run.Trigger) && run.Steps.Count > 0)
            .Take(RunLimit);

        var blocks = new List<List<ToolChatMessage>>();
        var room = TextLimit;
        foreach (var run in chosen)
        {
            var steps = NewestThatFit(run.Steps, room);
            if (steps.Count == 0)
            {
                break;
            }

            room -= steps.Sum(Length);
            blocks.Add(Block(run, steps, blocks.Count, zone));
        }

        blocks.Reverse();
        return blocks.SelectMany(block => block).ToList();
    }

    // A long run keeps its last steps, which are closest to its answer.
    static List<AgentStep> NewestThatFit(List<AgentStep> steps, int room)
    {
        var first = steps.Count;
        while (first > 0 && Length(steps[first - 1]) <= room)
        {
            first--;
            room -= Length(steps[first]);
        }

        return steps.Skip(first).ToList();
    }

    static int Length(AgentStep step)
    {
        return step.Arguments.Length + step.Answer.Length;
    }

    static List<ToolChatMessage> Block(AgentRun run, List<AgentStep> steps, int runNumber, TimeZoneInfo zone)
    {
        var calls = steps
            .Select((step, index) => new ToolCall(CallId(runNumber, index), step.Tool, ValidArguments(step.Arguments)))
            .ToList();

        var when = AgentFormat.Local(run.StartedUtc, zone);
        var messages = new List<ToolChatMessage>
        {
            ToolChatMessage.User($"Earlier in our conversation, at {when}, you looked this up. It may have changed since."),
            ToolChatMessage.Assistant(null, calls)
        };

        for (var index = 0; index < steps.Count; index++)
        {
            messages.Add(ToolChatMessage.ToolResult(calls[index].Id, steps[index].Answer));
        }

        return messages;
    }

    // Nine letters and digits, because some servers accept no other length.
    static string CallId(int runNumber, int stepNumber)
    {
        return $"e{runNumber}{stepNumber:D7}";
    }

    // The run log cuts long arguments, and a server may refuse a call whose arguments are not JSON.
    static string ValidArguments(string arguments)
    {
        try
        {
            using var document = JsonDocument.Parse(arguments);
            return arguments;
        }
        catch (JsonException)
        {
            return "{}";
        }
    }
}
