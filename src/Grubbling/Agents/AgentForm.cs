namespace Grubbling.Agents;

// What the page sends for an agent. A number or the status that is left out keeps its value, or the default for a new agent.
public sealed record AgentForm(
    string? Name,
    string? Mission,
    string? ModelId,
    List<AgentSchedule>? Schedule,
    AgentScope? Scope,
    List<string>? Tools,
    string? Status,
    int? MaxRunsPerDay,
    int? MaxToolCalls,
    List<AgentEvent>? Events = null,
    List<string>? NotifyTargets = null,
    List<AgentActionRight>? Actions = null,
    string? ActMode = null,
    List<string>? Instructions = null,
    string? Cron = null);

// Copies a form onto an agent. Blank text is trimmed, and missing lists become empty ones, so the checks see what was typed.
public static class AgentForms
{
    public static void Apply(AgentForm form, Agent agent)
    {
        agent.Name = Trimmed(form.Name);
        agent.Mission = Trimmed(form.Mission);
        agent.ModelId = NullIfBlank(form.ModelId);
        agent.Schedule = form.Schedule ?? [];
        agent.Cron = NullIfBlank(form.Cron);
        agent.Events = (form.Events ?? []).Select(EventOf).ToList();
        agent.Scope = ScopeOf(form.Scope);
        agent.Tools = (form.Tools ?? []).Distinct().ToList();
        agent.NotifyTargets = (form.NotifyTargets ?? []).Select(Trimmed).Distinct().ToList();
        agent.Actions = (form.Actions ?? []).Select(RightOf).ToList();
        agent.ActMode = form.ActMode ?? agent.ActMode;
        agent.Instructions = (form.Instructions ?? []).Select(Trimmed).Distinct().ToList();
        agent.Status = form.Status ?? agent.Status;
        agent.MaxRunsPerDay = form.MaxRunsPerDay ?? agent.MaxRunsPerDay;
        agent.MaxToolCalls = form.MaxToolCalls ?? agent.MaxToolCalls;
    }

    static AgentScope ScopeOf(AgentScope? scope)
    {
        return new AgentScope
        {
            WholeHome = scope?.WholeHome ?? false,
            Areas = (scope?.Areas ?? []).Select(Trimmed).ToList(),
            EntityIds = (scope?.EntityIds ?? []).Select(Trimmed).ToList()
        };
    }

    // A blank entity, state or Grubbling kind is null, so "any change" and the other empty fields read the same as the rules.
    static AgentEvent EventOf(AgentEvent ev)
    {
        return new AgentEvent
        {
            Kind = Trimmed(ev.Kind),
            EntityId = NullIfBlank(ev.EntityId),
            To = NullIfBlank(ev.To),
            Above = ev.Above,
            Below = ev.Below,
            ForMinutes = ev.ForMinutes,
            Event = NullIfBlank(ev.Event),
            AgentId = NullIfBlank(ev.AgentId)
        };
    }

    // A blank device stays blank, so the checks name it as a row with no device.
    static AgentActionRight RightOf(AgentActionRight right)
    {
        return new AgentActionRight
        {
            EntityId = Trimmed(right.EntityId),
            Services = (right.Services ?? []).Select(Trimmed).Distinct().ToList()
        };
    }

    static string Trimmed(string? value)
    {
        return value?.Trim() ?? string.Empty;
    }

    static string? NullIfBlank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
