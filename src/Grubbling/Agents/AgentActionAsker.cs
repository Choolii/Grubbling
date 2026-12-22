namespace Grubbling.Agents;

// Asks the user to approve an agent's action. The request is stored, the agent's notify targets hear about it, and the tool's
// answer says the user was asked. Nothing in the home changes here. The tools answer a test run before they get this far.
public sealed class AgentActionAsker(AgentActionStore requests, AgentActionNotifier notifier, TimeProvider timeProvider)
{
    public async Task<string> AskAsync(Agent agent, AgentToolContext context, AgentActionRequest request, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        request.AgentId = agent.Id;
        request.RunId = context.RunId;
        request.CreatedUtc = now;
        request.ExpiresUtc = now + AgentActionStore.Lifetime;

        // The limit is checked when the request is saved, so two runs at once cannot both pass it.
        if (!await requests.AddAsync(request, ct))
        {
            return AgentAnswer.Error(
                $"The agent already has {AgentActionStore.MaxPendingPerAgent} actions waiting for the user. Wait until the user has answered them.");
        }

        await notifier.NotifyAsync(agent, request, ct);
        return AgentAnswer.Json(new { ok = true, askedTheUser = true, requestId = request.Id });
    }
}
