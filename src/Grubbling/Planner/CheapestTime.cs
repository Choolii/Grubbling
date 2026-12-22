namespace Grubbling.Planner;

// Picks the cheapest time that adds up to what a device needs. Pure: the caller passes in the prices and the window.
public static class CheapestTime
{
    // Each start wears the device and can waste heat, so a split must clearly pay off. A split is used only when it saves
    // at least this share of the cost of the cheapest single run. Smaller savings are not worth the extra switching.
    public const decimal MinSplitSaving = 0.10m;

    // Returns the chosen time as blocks, sorted by start. The total is exactly need when the window has that much
    // priced time, and all of the window's priced time when it has less.
    public static List<TimeBlock> Pick(List<PriceSlot> slots, DateTimeOffset fromUtc, DateTimeOffset toUtc, TimeSpan need)
    {
        if (need <= TimeSpan.Zero)
        {
            return [];
        }

        var pieces = ClipToWindow(slots, fromUtc, toUtc);
        var split = MergeTouching(TakeCheapest(pieces, need));
        return PreferOneRun(pieces, split, need);
    }

    // The cheapest single unbroken run of need inside the window. A OneRun device is never split, so no split is weighed.
    // Returns nothing when no unbroken priced run of that length fits.
    public static List<TimeBlock> PickOneRun(List<PriceSlot> slots, DateTimeOffset fromUtc, DateTimeOffset toUtc, TimeSpan need)
    {
        if (need <= TimeSpan.Zero)
        {
            return [];
        }

        var pieces = ClipToWindow(slots, fromUtc, toUtc);
        var run = CheapestRun.Find(pieces, need);
        return run is null ? [] : [run];
    }

    // The cheapest pieces are the cheapest possible time, so a split costs no more than any single run. The run is kept
    // unless the split saves enough over it.
    static List<TimeBlock> PreferOneRun(List<PriceSlot> pieces, List<TimeBlock> split, TimeSpan need)
    {
        // A split that is already one run has nothing to compare with.
        if (split.Count <= 1)
        {
            return split;
        }

        // With no unbroken run long enough, the split is the only choice.
        var run = CheapestRun.Find(pieces, need);
        if (run is null)
        {
            return split;
        }

        var splitCost = split.Sum(block => PriceCost.Of(pieces, block.StartUtc, block.EndUtc));
        var runCost = PriceCost.Of(pieces, run.StartUtc, run.EndUtc);
        if (SplitPaysOff(splitCost, runCost))
        {
            return split;
        }

        return [run];
    }

    // The split must save MinSplitSaving of the run's cost. The size of the cost is used, so a negative run still needs
    // the same share. A run that costs nothing has no share to save, so any saving at all is enough. A tie keeps the run.
    static bool SplitPaysOff(decimal splitCost, decimal runCost)
    {
        var saving = runCost - splitCost;
        if (saving <= 0)
        {
            return false;
        }

        return saving >= Math.Abs(runCost) * MinSplitSaving;
    }

    // The parts of the slots inside the window. A slot that sticks out at either end is cut to fit.
    static List<PriceSlot> ClipToWindow(List<PriceSlot> slots, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        var pieces = new List<PriceSlot>();
        foreach (var slot in slots)
        {
            var start = Times.Later(slot.StartUtc, fromUtc);
            var end = Times.Earlier(slot.EndUtc, toUtc);
            if (end <= start)
            {
                continue;
            }

            pieces.Add(slot with { StartUtc = start, EndUtc = end });
        }

        return pieces;
    }

    // Cheapest first. Equal prices take the earlier slot, so the same prices always give the same plan.
    static List<TimeBlock> TakeCheapest(List<PriceSlot> pieces, TimeSpan need)
    {
        var remaining = need;
        var chosen = new List<TimeBlock>();

        foreach (var piece in pieces.OrderBy(item => item.Price).ThenBy(item => item.StartUtc))
        {
            if (remaining <= TimeSpan.Zero)
            {
                break;
            }

            // The last piece taken may be longer than what is left. It is cut short, but keeps its start.
            var pieceLength = piece.EndUtc - piece.StartUtc;
            var length = pieceLength < remaining ? pieceLength : remaining;

            chosen.Add(new TimeBlock(piece.StartUtc, piece.StartUtc + length));
            remaining -= length;
        }

        return chosen;
    }

    // Pieces that touch become one block, so a run made of two cheap hours reads as one run in the plan.
    static List<TimeBlock> MergeTouching(List<TimeBlock> chosen)
    {
        return BlockMerge.Merge(chosen, block => block.StartUtc, block => block.EndUtc, (block, end) => block with { EndUtc = end });
    }
}
