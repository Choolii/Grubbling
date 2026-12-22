using System.Globalization;
using System.Text.Json;
using Grubbling.Agents;
using Grubbling.Expectations;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Rules;
using Grubbling.Settings;

namespace Grubbling.Executor;

// The only code that calls Home Assistant services for the executor. The instruction may have been paused, the home
// may have changed, or the user may have touched the device since the trigger fired. So every call is checked here first.
public sealed class ServiceRunner(
    InstructionStore instructions,
    DeviceLookup devices,
    HomeAssistantClient homeAssistant,
    HomeClock clock,
    OverrideTracker overrides,
    ActionLog log,
    ServiceRetry retry,
    GrubblingSettings settings,
    AgentCalls agentCalls,
    PendingStateChecks stateChecks,
    TimeProvider timeProvider)
{
    // Every outcome is logged with its reason, so nothing happens without a trace in the action log.
    public async Task<ActionOutcome> RunAsync(ActionRequest request, CancellationToken ct)
    {
        var result = await RunWithReasonAsync(request, ct);
        return result.Outcome;
    }

    // The same as RunAsync, and also the line the log kept for the outcome. An agent's answer shows that line.
    public async Task<ServiceResult> RunWithReasonAsync(ActionRequest request, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Reason);

        // The first check that fails decides the outcome, so the order matters.
        var instruction = request.AgentId is null ? await instructions.GetAsync(request.InstructionId, ct) : null;
        var ownerProblem = request.AgentId is { } agentId
            ? await agentCalls.FindProblemAsync(agentId, ct)
            : FindInstructionProblem(request, instruction);
        if (ownerProblem is not null)
        {
            return await SkipAsync(request, ownerProblem, ct);
        }

        // A device the user protected is never switched, even by a goal planned before the protection was set.
        var protectedName = await FindProtectedNameAsync(request, ct);
        if (protectedName is not null)
        {
            var message = await RecordAsync(LogKinds.Skipped, request, $"{protectedName} is protected, so Grubbling did not switch it.", ct);
            return new ServiceResult(ActionOutcome.Skipped, message);
        }

        var deviceProblem = await FindDeviceProblemAsync(request, ct);
        if (deviceProblem is not null)
        {
            return await SkipAsync(request, deviceProblem, ct);
        }

        var manualOverride = await FindOverrideAsync(request, ct);
        if (manualOverride is not null)
        {
            return await OverriddenAsync(request, manualOverride, ct);
        }

        if (settings.DryRun || request.PreviewOnly || instruction?.PreviewOnly == true)
        {
            return await DryRunAsync(request, ct);
        }

        return await CallAsync(request, ct);
    }

    // The instruction may have been paused or deleted after the trigger fired. Only an active one may act.
    static string? FindInstructionProblem(ActionRequest request, Instruction? instruction)
    {
        // A restore puts back what Grubbling changed, so it is allowed after the instruction was paused. The protection,
        // override and device checks below still apply to it.
        if (request.IsRestore)
        {
            return null;
        }

        if (instruction?.Status == InstructionStatus.Active)
        {
            return null;
        }

        return "the instruction is no longer active.";
    }

    // The protection is read fresh for the device, so a protection set after the plan was made is respected.
    // Returns the device's friendly name when it is protected, or null when it is not, or when it names no device.
    async Task<string?> FindProtectedNameAsync(ActionRequest request, CancellationToken ct)
    {
        var entityId = request.EntityId;
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return null;
        }

        var device = await devices.FindDeviceAsync(entityId, ct);
        if (device is null || !device.IsProtected)
        {
            return null;
        }

        return device.Name;
    }

    // The home may have changed since activation, so the drafting checks run again for this one action.
    // That covers a missing device, a service that is not allowed, and a protected device.
    async Task<string?> FindDeviceProblemAsync(ActionRequest request, CancellationToken ct)
    {
        var checkable = await DevicesForAsync(request, ct);
        var findings = new Findings();

        ActionChecks.CheckAll([ToRuleAction(request)], checkable, findings);
        if (findings.Problems.Count == 0)
        {
            return null;
        }

        return string.Join(" ", findings.Problems);
    }

    // Only the device this action names is read. A notify action names none, so it has no device to check.
    // Protection is read fresh for that device (see DeviceLookup.FindDeviceAsync), never from an old snapshot.
    async Task<Dictionary<string, HomeDevice>> DevicesForAsync(ActionRequest request, CancellationToken ct)
    {
        var found = new Dictionary<string, HomeDevice>();
        var entityId = request.EntityId;
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return found;
        }

        var device = await devices.FindDeviceAsync(entityId, ct);
        if (device is not null)
        {
            found[device.EntityId] = device;
        }

        return found;
    }

    // Overrides belong to devices. An action without a device has nothing to back off from.
    async Task<ManualOverride?> FindOverrideAsync(ActionRequest request, CancellationToken ct)
    {
        if (!HasEntity(request))
        {
            return null;
        }

        var active = await overrides.ActiveOverridesAsync(timeProvider.GetUtcNow(), ct);
        return active.FirstOrDefault(item => item.EntityId == request.EntityId);
    }

    // The user changed the device by hand, so Grubbling leaves it. The log says when Grubbling starts again.
    async Task<ServiceResult> OverriddenAsync(ActionRequest request, ManualOverride manualOverride, CancellationToken ct)
    {
        var resumes = await clock.ToLocalAsync(manualOverride.UntilUtc, ct);
        var time = resumes.ToString("HH:mm", CultureInfo.InvariantCulture);

        var message = $"Skipped {CallText(request)} because you changed {request.EntityId} by hand. Grubbling resumes at {time}.";
        var logged = await RecordAsync(LogKinds.Override, request, message, ct, new LogDetail("Holds back until", time));
        return new ServiceResult(ActionOutcome.Overridden, logged);
    }

    // Dry run writes down what would have happened, so the user can judge the plan before anything changes.
    async Task<ServiceResult> DryRunAsync(ActionRequest request, CancellationToken ct)
    {
        var reason = await agentCalls.ReasonTextAsync(request, ct);
        var message = await RecordAsync(LogKinds.DryRun, request, $"Would call {CallText(request)}: {reason}", ct,
            [.. ActionDetails.SettingOf(request.Data), new LogDetail("Mode", "dry run, nothing was switched")]);
        return new ServiceResult(ActionOutcome.DryRun, message);
    }

    async Task<ServiceResult> SkipAsync(ActionRequest request, string reason, CancellationToken ct)
    {
        var message = await RecordAsync(LogKinds.Skipped, request, $"Skipped {CallText(request)}: {reason}", ct);
        return new ServiceResult(ActionOutcome.Skipped, message);
    }

    // Only the checked entity and the data are sent. The service name was checked above, so it has exactly one dot.
    async Task<ServiceResult> CallAsync(ActionRequest request, CancellationToken ct)
    {
        var parts = request.Service.Split('.');
        var data = BuildServiceData(request);

        var result = await retry.RunAsync(token => CallOnceAsync(request, parts[0], parts[1], data, token), ct);
        if (result.Error is null)
        {
            var reason = await agentCalls.ReasonTextAsync(request, ct);
            var ranMessage = await RecordAsync(LogKinds.Ran, request, reason, ct, ActionDetails.SettingOf(request.Data));
            ExpectState(request);
            return new ServiceResult(ActionOutcome.Ran, ranMessage);
        }

        var attempts = result.Attempts == 1 ? "1 attempt" : $"{result.Attempts} attempts";
        var message = $"{CallText(request)} failed after {attempts}: {result.Error.Message}";
        var failedMessage = await RecordAsync(LogKinds.Failed, request, message, ct,
            [.. ActionDetails.SettingOf(request.Data), new LogDetail("Error", result.Error.Message)]);
        return new ServiceResult(ActionOutcome.Failed, failedMessage);
    }

    // A call that went through is checked a little later: the device should show what it was asked for.
    void ExpectState(ActionRequest request)
    {
        var expected = ExpectedState.Of(request.Service, request.EntityId, request.Data);
        if (expected is null)
        {
            return;
        }

        var dueUtc = timeProvider.GetUtcNow() + StateFollowThrough.Delay;
        stateChecks.Add(new PendingStateCheck(request, expected, dueUtc, request.IsRetry));
    }

    // Each attempt is recorded just before it is sent, so a state change that arrives late is still recognised as ours.
    async Task CallOnceAsync(ActionRequest request, string domain, string service, Dictionary<string, object?> data, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.EntityId))
        {
            overrides.RememberOwnCall(request.EntityId, timeProvider.GetUtcNow());
        }

        await homeAssistant.CallServiceAsync(domain, service, data, ct);
    }

    // Home Assistant merges data into the call's target, so a target key here would pick a different device.
    // ActionChecks already refuses those keys. They are dropped here too, as a second guard.
    static Dictionary<string, object?> BuildServiceData(ActionRequest request)
    {
        var data = new Dictionary<string, object?>();
        var extra = request.Data ?? new Dictionary<string, JsonElement>();

        foreach (var pair in extra)
        {
            if (ActionChecks.IsTargetKey(pair.Key))
            {
                continue;
            }

            data[pair.Key] = pair.Value;
        }

        if (HasEntity(request))
        {
            data["entity_id"] = request.EntityId;
        }

        return data;
    }

    // The entry carries the service, the target and the planned time (see ActionDetails), and the extra pairs of the outcome.
    // An agent's call carries the agent's id and name. The line written is returned, so the caller can give it on.
    async Task<string> RecordAsync(string kind, ActionRequest request, string message, CancellationToken ct, params LogDetail[] extra)
    {
        var details = ActionDetails.Of(request.Service, request.EntityId, await PlannedTextAsync(request.PlannedUtc, ct));
        details.AddRange(extra);

        var entry = new LogEntry
        {
            TimeUtc = timeProvider.GetUtcNow(),
            Kind = kind,
            InstructionId = AgentCalls.InstructionIdOf(request),
            EntityId = request.EntityId,
            Service = request.Service,
            Message = message,
            Details = details,
            AgentId = request.AgentId,
            AgentName = await agentCalls.NameOfAsync(request, ct)
        };

        await log.AddAsync(entry, ct);
        return message;
    }

    // The planned time in the home's zone, as the user sees it on the plan. Null when the call was not planned.
    async Task<string?> PlannedTextAsync(DateTimeOffset? plannedUtc, CancellationToken ct)
    {
        if (plannedUtc is not { } planned)
        {
            return null;
        }

        var local = await clock.ToLocalAsync(planned, ct);
        return local.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    // The executor and the log both name calls this way, so the wording lives in one place.
    public static string DescribeCall(string service, string? entityId)
    {
        if (string.IsNullOrWhiteSpace(entityId))
        {
            return service;
        }

        return $"{service} on {entityId}";
    }

    static string CallText(ActionRequest request)
    {
        return DescribeCall(request.Service, request.EntityId);
    }

    static bool HasEntity(ActionRequest request)
    {
        return !string.IsNullOrWhiteSpace(request.EntityId);
    }

    static RuleAction ToRuleAction(ActionRequest request)
    {
        return new RuleAction
        {
            Service = request.Service,
            EntityId = request.EntityId,
            Data = request.Data
        };
    }
}
