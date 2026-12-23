using System.Globalization;
using System.Reflection;

namespace Grubbling.Agents;

// The system prompt of a run. The prompt text lives in Prompts/Agent.md and is compiled in (see Grubbling.csproj).
// After it come the mission, the agent's notes, the recent conversation of a chat run, what started the run, the local time and the home's zone.
public static class AgentPrompt
{
    const string ResourceName = "Grubbling.Agent.md";

    // The paragraph about acting. It is added only for an agent that has an act tool, so an agent without one is not told about it.
    const string ActResourceName = "Grubbling.AgentActs.md";

    const string NowFormat = "yyyy-MM-dd HH:mm dddd";

    static readonly Lazy<string> Template = new(() => LoadResource(ResourceName));

    static readonly Lazy<string> ActTemplate = new(() => LoadResource(ActResourceName));

    // What a weekly look back is for. Added only to that run, with the runs it reads.
    static readonly Lazy<string> ReviewTemplate = new(() => LoadResource("Grubbling.SelfReview.md"));

    // The notes, the conversation and the suggestions are optional, so a run without them, such as a test of the prompt, still builds.
    // The conversation is empty for every run that is not a chat run. The reviewed runs are null for every run that is not
    // a weekly look back.
    public static string Build(
        Agent agent,
        string trigger,
        DateTimeOffset localNow,
        TimeZoneInfo zone,
        IReadOnlyList<AgentNote>? notes = null,
        IReadOnlyList<AgentMessage>? conversation = null,
        IReadOnlyList<AgentSuggestion>? suggestions = null,
        IReadOnlyList<AgentRun>? reviewed = null,
        IReadOnlyList<AgentActionRequest>? changes = null)
    {
        var now = localNow.ToString(NowFormat, CultureInfo.InvariantCulture);
        var act = HasActTool(agent) ? ActTemplate.Value.Trim() : null;

        var sections = new List<string> { Template.Value.TrimEnd() };
        if (act is not null)
        {
            sections.Add(act);
        }

        sections.Add($"Mission:\n{agent.Mission}");
        sections.Add(AgentPromptSections.Notes(notes ?? []));

        if (suggestions is { Count: > 0 })
        {
            sections.Add(AgentPromptSections.Suggestions(suggestions));
        }

        if (changes is { Count: > 0 })
        {
            sections.Add(AgentPromptSections.Changes(changes, localNow));
        }

        if (conversation is { Count: > 0 })
        {
            sections.Add(AgentPromptSections.Conversation(conversation, zone));
        }

        if (reviewed is not null)
        {
            sections.Add(ReviewTemplate.Value.Trim());
            sections.Add(SelfReviewText.Runs(reviewed, zone));
        }

        sections.Add($"Started by: {trigger}\nNow: {now}\nHome time zone: {zone.Id}");
        return string.Join("\n\n", sections);
    }

    static bool HasActTool(Agent agent)
    {
        return agent.Tools.Contains(CallServiceTool.ToolName)
            || agent.Tools.Contains(PauseInstructionTool.ToolName)
            || agent.Tools.Contains(ResumeInstructionTool.ToolName);
    }

    static string LoadResource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The agent prompt {name} is missing from the build.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
