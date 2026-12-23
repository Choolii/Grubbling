using Grubbling.Executor;
using Grubbling.Mcp;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Agents;

// The user's answer to a request. Approve claims the request once, then runs it at that moment with the same checks as any call,
// and keeps what happened. Reject only marks it. A request that is not waiting any more is answered with the reason, and runs nothing.
public sealed class AgentActionApprover(
    AgentActionStore requests,
    AgentStore agents,
    ServiceRunner runner,
    InstructionService instructions,
    EntityDisabler disabler,
    EntityPurger purger,
    ChatChangeRunner chatChanges,
    AgentChatRuns chats,
    ActionLog log,
    GrubblingSettings settings,
    TimeProvider timeProvider,
    ILogger<AgentActionApprover> logger)
{
    public async Task<AgentActionReply> ApproveAsync(string id, CancellationToken ct)
    {
        // Claimed first, so a second click is answered as already answered, and the action runs once.
        var answer = await requests.AnswerAsync(id, AgentActionStatus.Approved, ct);
        if (answer != AgentActionAnswer.Answered)
        {
            return new AgentActionReply(answer, string.Empty);
        }

        var request = await requests.GetAsync(id, ct);
        var outcome = request is null ? "The request was not found, so nothing was done." : await RunApprovedAsync(request, ct);
        // Kept even when the page has gone, so the card never stays without an outcome.
        await requests.SetOutcomeAsync(id, outcome, CancellationToken.None);
        await ContinueChatAsync(id, CancellationToken.None);
        return new AgentActionReply(AgentActionAnswer.Answered, outcome);
    }

    public async Task<AgentActionReply> RejectAsync(string id, CancellationToken ct)
    {
        var answer = await requests.AnswerAsync(id, AgentActionStatus.Rejected, ct);
        await ContinueChatAsync(id, ct);
        return new AgentActionReply(answer, string.Empty);
    }

    // After the user has answered the cards in the chat, Grubbling goes on with what it was doing.
    async Task ContinueChatAsync(string id, CancellationToken ct)
    {
        var request = await requests.GetAsync(id, ct);
        if (request is not null && MainAgent.Is(request.AgentId))
        {
            await chats.ContinueAfterApprovalAsync(ct);
        }
    }

    // A failure to reach Home Assistant is kept as the outcome, so the user sees why the action did not happen.
    async Task<string> RunApprovedAsync(AgentActionRequest request, CancellationToken ct)
    {
        try
        {
            return await RunAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            return $"Could not run it: {ex.Message}";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return "It took too long to answer. Look whether it was done before you try again.";
        }
        catch (Exception ex) when (MainAgent.Is(request.AgentId))
        {
            // The card must not say that it is still working. The log has the whole error.
            logger.LogError(ex, "The change {Tool} from the chat failed.", request.Service);
            return $"It did not work. {ex.Message}";
        }
    }

    async Task<string> RunAsync(AgentActionRequest request, CancellationToken ct)
    {
        // A change from the chat runs to its end even when the user leaves the page, since a draft can take a while.
        if (MainAgent.Is(request.AgentId))
        {
            return await chatChanges.RunAsync(request, CancellationToken.None);
        }

        var agent = await AgentForAsync(request, ct);
        if (agent is null || agent.Status != AgentStatus.Active)
        {
            return "The agent is no longer active, so nothing was done.";
        }

        if (request.InstructionId is not null)
        {
            return await ChangeInstructionAsync(agent, request, request.InstructionId, ct);
        }

        if (request.Service == AgentActionServices.DisableEntity)
        {
            return await disabler.RunAsync(agent, request, ct);
        }

        if (request.Service == AgentActionServices.PurgeHistory)
        {
            return await purger.RunAsync(agent, request, ct);
        }

        return await CallAsync(agent, request, ct);
    }

    // The Storage tab's requests name no saved agent, so the page's own agent is built for the service asked. Every other
    // request names its agent, which must still be there.
    async Task<Agent?> AgentForAsync(AgentActionRequest request, CancellationToken ct)
    {
        if (request.AgentId == StoragePageAgent.Id)
        {
            return StoragePageAgent.For(request.Service);
        }

        return await agents.GetAsync(request.AgentId, ct);
    }

    // The right is read again, since the user may have taken it away after the request was made. The call then goes through
    // ServiceRunner, which checks the device, the protection, any manual change and dry run.
    async Task<string> CallAsync(Agent agent, AgentActionRequest request, CancellationToken ct)
    {
        var entityId = request.EntityId ?? string.Empty;
        if (!AgentActionRules.IsListed(agent, entityId, request.Service))
        {
            var message = $"Skipped {ServiceRunner.DescribeCall(request.Service, entityId)}: the agent may no longer act on it.";
            await log.AddAsync(new LogEntry
            {
                TimeUtc = timeProvider.GetUtcNow(),
                Kind = LogKinds.Skipped,
                AgentId = agent.Id,
                AgentName = agent.Name,
                EntityId = entityId,
                Service = request.Service,
                Message = message
            }, ct);
            return message;
        }

        var result = await runner.RunWithReasonAsync(new ActionRequest
        {
            InstructionId = string.Empty,
            AgentId = agent.Id,
            Service = request.Service,
            EntityId = entityId,
            Data = request.Data,
            Reason = request.Reason
        }, ct);

        return result.Why;
    }

    // A pause or a resume goes through InstructionService, the same as the instruction page. Dry run changes nothing, and says so.
    async Task<string> ChangeInstructionAsync(Agent agent, AgentActionRequest request, string instructionId, CancellationToken ct)
    {
        if (!agent.Instructions.Contains(instructionId))
        {
            return "The agent may no longer pause or resume that instruction, so nothing was done.";
        }

        var isPause = request.Service == AgentActionServices.PauseInstruction;
        if (settings.DryRun)
        {
            return $"Dry run: nothing was {(isPause ? "paused" : "resumed")}.";
        }

        try
        {
            if (isPause)
            {
                await instructions.PauseAsync(instructionId, ct);
            }
            else
            {
                await instructions.ActivateAsync(instructionId, ct);
            }
        }
        catch (InstructionNotFoundException ex)
        {
            return ex.Message;
        }
        catch (InstructionStateException ex)
        {
            return ex.Message;
        }
        catch (InstructionConflictException ex)
        {
            return ex.Message;
        }

        var message = $"{agent.Name}: {request.Reason}";
        await log.AddAsync(new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = isPause ? LogKinds.Paused : LogKinds.Resumed,
            InstructionId = instructionId,
            AgentId = agent.Id,
            AgentName = agent.Name,
            Message = message
        }, ct);

        return message;
    }
}

// What the approve or reject answer says: what happened to the request, and for an approval, what the action did.
public sealed record AgentActionReply(AgentActionAnswer Answer, string Text);
