namespace Grubbling.Llm;

// Local models often wrap their JSON in a markdown code fence, or put their reasoning in a think block first.
// Both are removed before parsing. Without this, a correct answer would count as broken and cost a retry.
public static class ReplyCleaner
{
    const string ThinkOpen = "<think>";
    const string ThinkClose = "</think>";
    const string Fence = "```";

    public static string Clean(string reply)
    {
        var text = RemoveThinkBlock(reply.Trim());
        return RemoveFence(text).Trim();
    }

    static string RemoveThinkBlock(string text)
    {
        if (!text.StartsWith(ThinkOpen, StringComparison.Ordinal))
        {
            return text;
        }

        var end = text.IndexOf(ThinkClose, StringComparison.Ordinal);

        // An unfinished block is left alone. The parser then reports it, instead of guessing where it ends.
        if (end < 0)
        {
            return text;
        }

        return text[(end + ThinkClose.Length)..].Trim();
    }

    static string RemoveFence(string text)
    {
        if (!text.StartsWith(Fence, StringComparison.Ordinal))
        {
            return text;
        }

        var body = text[Fence.Length..];

        // The first line can hold a language tag such as "json". It is dropped when it holds no JSON.
        var firstLineEnd = body.IndexOf('\n');
        if (firstLineEnd >= 0 && !body[..firstLineEnd].Contains('{'))
        {
            body = body[(firstLineEnd + 1)..];
        }

        var trimmed = body.TrimEnd();
        if (trimmed.EndsWith(Fence, StringComparison.Ordinal))
        {
            return trimmed[..^Fence.Length];
        }

        return body;
    }
}
