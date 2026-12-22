namespace Grubbling.Rules;

// Merges two instructions that change the same device into one, so they do not fight over it. The device keeps the
// instruction it had: the other's text goes after its own, the AI drafts the two as one, and the other is deleted.
// The text that comes last wins where the two disagree (see DraftInstruction.md), so the newer wish wins.
// The merged instruction is left paused or ready, for the user to read before switching it on.
public sealed class InstructionMerger(InstructionService instructions)
{
    public async Task<Instruction> MergeAsync(string fromId, string intoId, CancellationToken ct = default)
    {
        var from = await instructions.GetAsync(fromId, ct);
        var into = await instructions.GetAsync(intoId, ct);

        if (!from.SameDevice.Any(shared => shared.Id == into.Id))
        {
            throw new InstructionStateException("Only two instructions that change the same device can be merged.");
        }

        // Checked before anything is paused, so a text that is too long changes nothing.
        var text = $"{into.Text}\n\n{from.Text}";
        if (text.Length > InstructionService.MaxTextLength)
        {
            throw new InstructionInputException(
                $"Together the two texts are longer than {InstructionService.MaxTextLength} characters. Shorten one of them first.");
        }

        await PauseIfActiveAsync(into, ct);
        await PauseIfActiveAsync(from, ct);

        var merged = await instructions.RedraftAsync(into.Id, text, ct);
        await instructions.DeleteAsync(from.Id, ct);
        return merged;
    }

    async Task PauseIfActiveAsync(Instruction instruction, CancellationToken ct)
    {
        if (instruction.Status == InstructionStatus.Active)
        {
            await instructions.PauseAsync(instruction.Id, ct);
        }
    }
}
