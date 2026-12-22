using Grubbling.Rules;

namespace Grubbling.HomeModel;

// Checks a handbook before it is saved: a name, parts the home has, each once, with a known role. Pure.
public static class HandbookChecks
{
    public static Findings Check(Handbook handbook, Func<string, bool> isInHome)
    {
        var findings = new Findings();

        if (string.IsNullOrWhiteSpace(handbook.Name))
        {
            findings.AddProblem("A handbook needs a name, such as \"Sauna heat pump\".");
        }

        if (handbook.Name.Length > Handbook.MaxNameLength)
        {
            findings.AddProblem($"The name is at most {Handbook.MaxNameLength} characters.");
        }

        if (handbook.Parts.Count == 0)
        {
            findings.AddProblem("Pick at least one device or sensor that belongs to it.");
        }

        if (handbook.Parts.Count > Handbook.MaxParts)
        {
            findings.AddProblem($"A handbook has at most {Handbook.MaxParts} parts.");
        }

        CheckParts(handbook.Parts, isInHome, findings);
        return findings;
    }

    // The text of one line, as the user or an agent wrote it. Null when it is fine.
    public static string? NoteProblem(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "Write what to keep in mind.";
        }

        if (text.Trim().Length > Handbook.MaxNoteLength)
        {
            return $"A line is at most {Handbook.MaxNoteLength} characters.";
        }

        return null;
    }

    static void CheckParts(List<HandbookPart> parts, Func<string, bool> isInHome, Findings findings)
    {
        foreach (var part in parts)
        {
            if (!isInHome(part.EntityId))
            {
                findings.AddProblem($"{part.EntityId} is not in the home.");
            }

            if (!HandbookRoles.All.Contains(part.Role))
            {
                findings.AddProblem($"'{part.Role}' is not a role. Use one of: {string.Join(", ", HandbookRoles.All)}.");
            }
        }

        var repeated = parts.GroupBy(part => part.EntityId).Where(group => group.Count() > 1).Select(group => group.Key);
        foreach (var entityId in repeated)
        {
            findings.AddProblem($"{entityId} is in the handbook twice.");
        }
    }
}
