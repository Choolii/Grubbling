using System.Net;
using System.Text.RegularExpressions;

namespace Grubbling.Prices;

// Turns a documentation page into plain text for the AI. Scripts and styles go first, because their text is code, not
// documentation. Only the start of the page is kept, so a long page does not fill the prompt.
public static class DocumentationText
{
    const int MaxLength = 8000;

    // A page is untrusted input, so every pattern has a time limit. A pattern that runs past it throws, and the client
    // turns that into a failed lookup instead of letting it hang.
    static readonly TimeSpan MatchLimit = TimeSpan.FromSeconds(2);

    static readonly Regex ScriptsAndStyles = new(
        "<(script|style)\\b.*?</\\1\\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline, MatchLimit);
    static readonly Regex Tags = new("<[^>]*>", RegexOptions.None, MatchLimit);
    static readonly Regex Spaces = new("\\s+", RegexOptions.None, MatchLimit);

    public static string FromHtml(string html)
    {
        var withoutCode = ScriptsAndStyles.Replace(html, " ");

        // A tag becomes a space, so two words that sit next to each other in the page do not run together.
        var withoutTags = Tags.Replace(withoutCode, " ");
        var text = Spaces.Replace(WebUtility.HtmlDecode(withoutTags), " ").Trim();

        return text.Length <= MaxLength ? text : text[..MaxLength];
    }
}
