namespace Grubbling.Agents;

// Finds tools by plain words. A word in the name counts more than one in the description, and the best come first.
public static class ToolSearch
{
    public const int MaxFound = 6;

    const int NamePoints = 3;

    const int DescriptionPoints = 1;

    // Shorter words, such as "of" and "my", say nothing about a tool.
    const int ShortestWord = 3;

    // Words that are in many descriptions and point to no tool.
    static readonly HashSet<string> Filler = new(StringComparer.OrdinalIgnoreCase) { "and", "are", "for", "from", "how", "the", "was", "what", "which", "why", "with" };

    public static List<string> Find(string query, IEnumerable<(string Name, string Description)> tools)
    {
        var words = query
            .Split([' ', ',', '.', '_', '-', '?', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Where(word => word.Length >= ShortestWord && !Filler.Contains(word))
            .Select(Stem)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return tools
            .Select(tool => (tool.Name, Points: words.Sum(word => PointsOf(word, tool.Name, tool.Description))))
            .Where(tool => tool.Points > 0)
            .OrderByDescending(tool => tool.Points)
            .ThenBy(tool => tool.Name, StringComparer.Ordinal)
            .Take(MaxFound)
            .Select(tool => tool.Name)
            .ToList();
    }

    // "overrides" also finds "override".
    static string Stem(string word)
    {
        return word.Length > ShortestWord ? word.TrimEnd('s', 'S') : word;
    }

    static int PointsOf(string word, string name, string description)
    {
        var points = name.Contains(word, StringComparison.OrdinalIgnoreCase) ? NamePoints : 0;
        return description.Contains(word, StringComparison.OrdinalIgnoreCase) ? points + DescriptionPoints : points;
    }
}
