using Grubbling.Llm;

namespace Grubbling.Rules;

// The follow-up as a person reads it: the questions the AI asked and the answers the user gave, in order.
// The first message is the text the user wrote. The page shows that under "You wrote", so it is left out here.
// The prompt and the home are never in the stored conversation (they go in the system prompt), so they cannot reach this list.
public static class FollowUpLines
{
    public static List<ConversationLine> Of(Instruction instruction)
    {
        var lines = new List<ConversationLine>();
        foreach (var message in instruction.Conversation.Skip(1))
        {
            lines.AddRange(LinesOf(message));
        }

        return lines;
    }

    // The AI keeps its questions one to a line, so each question is a line of its own. A user's answer can run over
    // several lines too, and the page shows each one the same way.
    static IEnumerable<ConversationLine> LinesOf(ChatMessage message)
    {
        var speaker = message.Role == "user" ? ConversationSpeaker.You : ConversationSpeaker.Ai;
        foreach (var part in message.Content.Split('\n'))
        {
            var text = part.Trim();
            if (text.Length > 0)
            {
                yield return new ConversationLine(speaker, text);
            }
        }
    }
}

// Who said a line. The page turns these into labels, so the words stay plain.
public static class ConversationSpeaker
{
    public const string You = "you";
    public const string Ai = "ai";
}

public sealed record ConversationLine(string Speaker, string Text);
