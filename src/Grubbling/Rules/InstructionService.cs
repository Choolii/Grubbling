using Grubbling.Automations;
using Grubbling.Agents;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Planner;
using Grubbling.Settings;

namespace Grubbling.Rules;

// The workflow around an instruction: draft it, answer its questions, change it, activate or pause it.
// Each public method is one user action. A move the status does not allow throws InstructionStateException.
//
// Two requests can work on one instruction at the same time. The store checks the version on save, so the
// second save fails with InstructionConflictException instead of overwriting the first. This is a version check,
// not a lock on the whole workflow: a lock held during an AI call would make Pause wait up to two minutes.
//
// The actions that change a rule's automation (activate, pause, delete, restore, let-go) also take the AutomationGate.
// They read the instruction again under that lock, so a sync pass or another action cannot act on a stale copy.
public sealed class InstructionService(
    InstructionStore store,
    ProviderStore providers,
    InstructionDrafter drafter,
    HomeOverview overview,
    HomeStore homes,
    PlanQueue plan,
    StoppedGoals stoppedGoals,
    AutomationSync automations,
    AutomationGate gate,
    ILogger<InstructionService> logger,
    GrubblingSettings settings,
    AgentStore? agents = null)
{
    // The text goes into the AI prompt on every request, so a long text costs tokens each time. 3000 is room for a
    // device with several price levels, its guards and its effect.
    public const int MaxTextLength = 3000;

    public async Task<List<Instruction>> ListAsync(CancellationToken ct = default)
    {
        var all = await store.ListAsync(ct);
        var home = await homes.LoadAsync(ct);
        foreach (var instruction in all)
        {
            ShowCurrentWarnings(instruction, all, home);
        }

        return all;
    }

    public async Task<Instruction> GetAsync(string id, CancellationToken ct = default)
    {
        return await WithCurrentWarningsAsync(await LoadAsync(id, ct), ct);
    }

    // Warnings are worked out when an instruction is read, from the instructions and devices as they are now, and are not
    // stored. A stored conflict goes stale as soon as the other rule is paused or deleted, and a goal's device warning goes
    // stale as soon as the device is saved. So neither is kept.
    async Task<Instruction> WithCurrentWarningsAsync(Instruction instruction, CancellationToken ct)
    {
        var all = await store.ListAsync(ct);
        var home = await homes.LoadAsync(ct);
        ShowCurrentWarnings(instruction, all, home);
        return instruction;
    }

    // Replaces the warnings the instruction carries with the ones that hold now.
    static void ShowCurrentWarnings(Instruction instruction, List<Instruction> all, HomeData home)
    {
        var ownWarnings = OwnWarnings(instruction, home);
        instruction.Warnings = [.. ownWarnings, .. InstructionValidator.FindConflicts(instruction, all), .. LimitClashes.Warnings(instruction, all)];
        instruction.SameDevice = InstructionValidator.FindSameDevice(instruction, all);

        // A limit and a goal on one device are a problem too. Like the warnings, the problem is worked out now, and a problem
        // kept from an earlier save is dropped, so nothing that is stale is shown.
        instruction.Problems = [.. instruction.Problems.Where(problem => !LimitClashes.IsClashProblem(problem)), .. LimitClashes.Problems(instruction, all)];
    }

    // A rule's own warnings were stored with it, so they are kept, except conflicts, which are worked out again.
    // A goal's warnings come from its device profile as it is now.
    static List<string> OwnWarnings(Instruction instruction, HomeData home)
    {
        if (instruction.Goal is { } goal)
        {
            var profile = home.Devices.FirstOrDefault(device => device.EntityId == goal.EntityId);

            // A device that is not in the home has no profile to set up, so the warnings would point at nothing.
            // The stored problem says the device is missing, so it is used instead of a Home Assistant call.
            if (profile is null && instruction.Problems.Any(EntityChecks.IsNotADevice))
            {
                return [];
            }

            return GoalChecks.DeviceWarnings(goal, profile);
        }

        return instruction.Warnings.Where(warning => !InstructionValidator.IsConflict(warning)).ToList();
    }

    // The model is named by the panel when there are several. Without one, the drafting model drafts.
    public async Task<Instruction> CreateAsync(string text, string? modelId = null, CancellationToken ct = default)
    {
        var instruction = new Instruction { Text = CheckText(text) };
        instruction.Conversation.Add(ChatMessage.User(instruction.Text));

        var model = await NamedOrDraftModelAsync(modelId, ct);
        await DraftAndSaveAsync(instruction, model, ct);
        return await WithCurrentWarningsAsync(instruction, ct);
    }

    // Only questions can be answered. The answer goes after the questions the AI asked last.
    public async Task<Instruction> AnswerAsync(string id, string answer, CancellationToken ct = default)
    {
        var reply = CheckText(answer);
        var instruction = await LoadAsync(id, ct);
        RequireStatus(instruction, "answer", InstructionStatus.NeedsInfo);

        instruction.Conversation.Add(ChatMessage.Assistant(string.Join("\n", instruction.Questions)));
        instruction.Conversation.Add(ChatMessage.User(reply));

        var model = await FollowUpModelAsync(instruction, ct);
        await DraftAndSaveAsync(instruction, model, ct);
        return await WithCurrentWarningsAsync(instruction, ct);
    }

    // The old conversation is dropped. The new text is the only thing the AI sees, so it starts fresh.
    public async Task<Instruction> RedraftAsync(string id, string newText, CancellationToken ct = default)
    {
        var text = CheckText(newText);
        var instruction = await LoadAsync(id, ct);
        RequireNotActive(instruction, "Pause the instruction before changing its text.");

        instruction.Text = text;
        instruction.Conversation = [ChatMessage.User(text)];

        var model = await FollowUpModelAsync(instruction, ct);
        await DraftAndSaveAsync(instruction, model, ct);
        return await WithCurrentWarningsAsync(instruction, ct);
    }

    public Task<Instruction> ActivateAsync(string id, CancellationToken ct = default)
    {
        return ActivateAsync(id, preview: false, ct);
    }

    public Task<Instruction> PreviewAsync(string id, CancellationToken ct = default)
    {
        return ActivateAsync(id, preview: true, ct);
    }

    Task<Instruction> ActivateAsync(string id, bool preview, CancellationToken ct)
    {
        return gate.RunAsync(async () =>
        {
            var instruction = await LoadAsync(id, ct);
            RequireStatus(instruction, preview ? "preview" : "activate", InstructionStatus.Ready, InstructionStatus.Paused);
            if (preview && instruction.Rule is null && instruction.Goal is null)
            {
                throw new InstructionStateException("Preview is available for rules and goals.");
            }

            instruction.PreviewOnly |= preview;
            var clashes = await RecheckAsync(instruction, ct);
            await SwitchOnAsync(instruction, blockedBy: clashes.Count > 0, ct);

            await store.SaveAsync(instruction, ct);
            return await WithCurrentWarningsAsync(instruction, ct);
        }, ct);
    }

    public Task<Instruction> GoLiveAsync(string id, CancellationToken ct = default)
    {
        return gate.RunAsync(async () =>
        {
            var instruction = await LoadAsync(id, ct);
            RequireStatus(instruction, "take live", InstructionStatus.Active);
            if (!instruction.PreviewOnly)
            {
                throw new InstructionStateException("This instruction is already live.");
            }

            if (settings.DryRun)
            {
                throw new InstructionStateException("Turn off dry run in the add-on configuration before going live.");
            }

            var clashes = await RecheckAsync(instruction, ct);
            var problems = instruction.Problems.Concat(clashes).ToList();
            if (problems.Count > 0)
            {
                throw new InstructionStateException(string.Join(" ", problems));
            }

            if (instruction.Rule is not null)
            {
                await GoLiveRuleAsync(instruction, ct);
            }
            else
            {
                await plan.RemoveForInstructionAsync(id, ct);
                await SaveLiveAsync(instruction, ct);
            }

            return await WithCurrentWarningsAsync(instruction, ct);
        }, ct);
    }

    async Task<List<string>> RecheckAsync(Instruction instruction, CancellationToken ct)
    {
        // Devices and other instructions may have changed since the draft or the start of preview.
        InstructionApplier.Recheck(instruction, await overview.BuildAsync(ct));
        return LimitClashes.Problems(instruction, await store.ListAsync(ct));
    }

    async Task GoLiveRuleAsync(Instruction instruction, CancellationToken ct)
    {
        await automations.RequireCurrentAsync(instruction, ct);
        instruction.PreviewOnly = false;
        try
        {
            var error = await automations.TryWriteAsync(instruction, ct: ct);
            if (error is not null)
            {
                throw new InstructionStateException(error);
            }

            await SaveLiveAsync(instruction, CancellationToken.None);
        }
        catch
        {
            // Home Assistant may have accepted the write before the request failed. Put the preview back.
            instruction.PreviewOnly = true;
            await SafeRun.RunAsync(async () =>
            {
                var error = await automations.TryWriteAsync(instruction);
                if (error is not null)
                {
                    throw new InstructionStateException(error);
                }
            }, logger, LogLevel.Error, CancellationToken.None,
                "Could not restore preview for rule {InstructionId} after going live failed.", instruction.Id);
            throw;
        }
    }

    Task SaveLiveAsync(Instruction instruction, CancellationToken ct)
    {
        instruction.PreviewOnly = false;
        instruction.ActivatedUtc = DateTimeOffset.UtcNow;
        return store.SaveAsync(instruction, ct);
    }

    // A rule becomes a Home Assistant automation here, so it is only Active once that automation is written. A goal is
    // planned by the planner and needs no automation. An adjustment has no rule, so it writes none either. Nothing plans
    // it yet, so switching it on changes nothing for now.
    async Task SwitchOnAsync(Instruction instruction, bool blockedBy, CancellationToken ct)
    {
        if (instruction.Problems.Count > 0 || blockedBy)
        {
            instruction.Status = InstructionStatus.Invalid;
            instruction.AutomationError = null;
            return;
        }

        instruction.AutomationError = instruction.Rule is null ? null : await automations.TryWriteAsync(instruction, ct: ct);
        if (instruction.AiDecision is not null && agents is not null)
        {
            await agents.SaveAsync(DecisionAgent(instruction), ct);
        }

        instruction.Status = instruction.AutomationError is null ? InstructionStatus.Active : InstructionStatus.Ready;

        if (instruction.Status == InstructionStatus.Active)
        {
            instruction.ActivatedUtc = DateTimeOffset.UtcNow;
        }
    }

    // The automation is deleted first. If Home Assistant cannot delete it, the rule would still run, so the instruction
    // stays active and the error goes back to the user. The delete is always sent, even when Grubbling has no record of
    // the automation, because a failed earlier write can leave one behind.
    // A changed automation is never deleted by a pause: the user chooses first what happens to it.
    public async Task<Instruction> PauseAsync(string id, CancellationToken ct = default)
    {
        return await gate.RunAsync(async () =>
        {
            var instruction = await LoadAsync(id, ct);
            RequireStatus(instruction, "pause", InstructionStatus.Active);
            RequireNotChanged(instruction);

            await automations.DeleteAsync(id, ct);

            if (agents is not null)
            {
                await agents.DeleteAsync(DecisionAgentId(instruction.Id), ct);
            }

            instruction.Status = InstructionStatus.Paused;
            ClearAutomation(instruction);
            await store.SaveAsync(instruction, ct);

            // A paused instruction must not keep timed actions waiting in the plan.
            await plan.RemoveForInstructionAsync(id, ct);
            await stoppedGoals.WarnIfStillOnAsync(instruction, ct);
            return await WithCurrentWarningsAsync(instruction, ct);
        }, ct);
    }

    // Returns false when no instruction has the id. An active instruction must be paused first.
    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
    {
        return await gate.RunAsync(async () =>
        {
            var instruction = await store.GetAsync(id, ct);
            if (instruction is null)
            {
                return false;
            }

            RequireNotActive(instruction, "Pause the instruction before deleting it.");

            // A goal has no automation, so Home Assistant is not asked about it.
            if (MayHaveAutomation(instruction))
            {
                await automations.DeleteAsync(id, ct);
            }

            var deleted = await store.DeleteAsync(id, ct);
            await plan.RemoveForInstructionAsync(id, ct);
            await stoppedGoals.WarnIfStillOnAsync(instruction, ct);
            return deleted;
        }, ct);
    }

    // "Use Grubbling's version": the automation is deleted and written again from the rule, which clears the flag. The
    // delete matters: Home Assistant merges a config write into the stored one, so keys the user added would stay.
    // A refusal from Home Assistant is kept on the instruction, so the card shows it.
    public async Task<Instruction> RestoreAutomationAsync(string id, CancellationToken ct = default)
    {
        return await gate.RunAsync(async () =>
        {
            var instruction = await LoadAsync(id, ct);
            RequireStatus(instruction, "restore the automation of", InstructionStatus.Active);
            RequireFlagged(instruction, "restore");

            instruction.AutomationError = await automations.TryWriteAsync(instruction, replace: true, ct: ct);
            await store.SaveAsync(instruction, ct);
            return await WithCurrentWarningsAsync(instruction, ct);
        }, ct);
    }

    // "Keep the Home Assistant version": Grubbling lets go of the automation and removes the instruction, so the
    // automation is the user's own from then on.
    public async Task LetGoAutomationAsync(string id, CancellationToken ct = default)
    {
        await gate.RunAsync(async () =>
        {
            var instruction = await LoadAsync(id, ct);
            RequireStatus(instruction, "let go of the automation of", InstructionStatus.Active);
            RequireFlagged(instruction, "let go of");

            await automations.LetGoAsync(id, ct);
            await store.DeleteAsync(id, ct);
        }, ct);
    }

    // The automation is gone after a pause, so nothing about it is kept on the instruction.
    static void ClearAutomation(Instruction instruction)
    {
        instruction.AutomationFingerprint = null;
        instruction.AutomationFlag = null;
        instruction.AutomationError = null;
    }

    static string DecisionAgentId(string instructionId) => "decision-" + instructionId;

    static Agent DecisionAgent(Instruction instruction)
    {
        var decision = instruction.AiDecision!;
        return new Agent
        {
            Id = DecisionAgentId(instruction.Id),
            Name = instruction.Summary ?? "AI decision",
            Mission = $"{decision.Purpose}\n\nYou are running an approved recurring decision for this instruction. First read get_price_curve. Decide from the current curve and call a listed service only when the user's purpose calls for it. Explain your decision in the summary.",
            ModelId = instruction.ProviderId,
            Scope = new AgentScope { EntityIds = [decision.EntityId] },
            Tools = ["get_price_curve", "call_service"],
            Events = [new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = decision.Trigger }],
            // A right names the service without its domain, such as turn_on.
            Actions = [new AgentActionRight { EntityId = decision.EntityId, Services = decision.Services.Select(AgentActionTable.ServiceOf).ToList() }],
            // Device settings remain the final permission. When the user enables agent actions for this device,
            // the approved recurring instruction can carry out its own decision without a second prompt.
            ActMode = AgentActModes.ActDirectly,
            MaxRunsPerDay = 4,
            MaxToolCalls = 4,
            Status = AgentStatus.Active
        };
    }

    // A rule that was ever written may have an automation. A goal never has one.
    static bool MayHaveAutomation(Instruction instruction)
    {
        return instruction.Rule is not null || instruction.AutomationFingerprint is not null;
    }

    static void RequireFlagged(Instruction instruction, string action)
    {
        if (instruction.AutomationFlag is not null)
        {
            return;
        }

        throw new InstructionStateException($"Cannot {action} the automation: it has not been changed in Home Assistant.");
    }

    static void RequireNotChanged(Instruction instruction)
    {
        if (instruction.AutomationFlag != AutomationFlags.Changed)
        {
            return;
        }

        throw new InstructionStateException("Choose 'Use Grubbling's version' or 'Keep the Home Assistant version' first.");
    }

    // One home snapshot serves both the AI prompt and the validator, so the draft is checked against
    // the same devices the model was shown.
    async Task DraftAndSaveAsync(Instruction instruction, ResolvedModel model, CancellationToken ct)
    {
        // Recorded before the draft, so a failed draft still says which AI was asked.
        instruction.ProviderId = model.Id;
        instruction.DraftedBy = DraftedByText(model);

        var home = await overview.BuildAsync(ct);
        try
        {
            var draft = await drafter.DraftAsync(model, instruction.Conversation, home, ct);
            InstructionApplier.ApplyDraft(instruction, draft, home);
        }
        catch (DraftFailedException ex)
        {
            // The user sees the reason on the instruction. The log keeps it too, so the failure is not hidden.
            logger.LogWarning(ex, "The AI's answer for instruction {InstructionId} could not be read.", instruction.Id);
            InstructionApplier.ApplyFailure(instruction, $"The AI's answer could not be read: {ex.Message}");
        }

        await store.SaveAsync(instruction, ct);
    }

    async Task<Instruction> LoadAsync(string id, CancellationToken ct)
    {
        var instruction = await store.GetAsync(id, ct);
        return instruction ?? throw new InstructionNotFoundException(id);
    }

    // A named model must exist. Without a name, the drafting model drafts.
    async Task<ResolvedModel> NamedOrDraftModelAsync(string? modelId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return await DraftModelAsync(ct);
        }

        var model = await providers.ResolveAsync(modelId, ct)
            ?? throw new InstructionInputException($"No AI model with id '{modelId}'.");
        return model with { Use = AiUses.Draft };
    }

    // A follow-up stays on the model that drafted the instruction, so the answers of two models can be compared.
    // If that model was deleted, the drafting model takes over, and DraftedBy shows which one was really used.
    async Task<ResolvedModel> FollowUpModelAsync(Instruction instruction, CancellationToken ct)
    {
        if (instruction.ProviderId is not null)
        {
            var kept = await providers.ResolveAsync(instruction.ProviderId, ct);
            if (kept is not null)
            {
                return kept with { Use = AiUses.Draft };
            }
        }

        return await DraftModelAsync(ct);
    }

    async Task<ResolvedModel> DraftModelAsync(CancellationToken ct)
    {
        return await providers.GetForJobAsync(AiJob.Draft, ct) ?? throw new NoAiProviderException();
    }

    // A snapshot of the provider's name, the model and its reasoning level. It still reads right after they are deleted.
    static string DraftedByText(ResolvedModel model)
    {
        var text = $"{model.ProviderName} · {model.Model}";
        return model.ReasoningEffort is null ? text : $"{text} · {model.ReasoningEffort}";
    }

    static string CheckText(string? text)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new InstructionInputException("The text is empty. Write what you want Grubbling to do.");
        }

        if (trimmed.Length > MaxTextLength)
        {
            throw new InstructionInputException($"The text is longer than {MaxTextLength} characters.");
        }

        return trimmed;
    }

    static void RequireStatus(Instruction instruction, string action, params string[] allowed)
    {
        if (allowed.Contains(instruction.Status))
        {
            return;
        }

        throw new InstructionStateException($"Cannot {action} an instruction that is {instruction.Status}.");
    }

    static void RequireNotActive(Instruction instruction, string message)
    {
        if (instruction.Status != InstructionStatus.Active)
        {
            return;
        }

        throw new InstructionStateException(message);
    }
}
