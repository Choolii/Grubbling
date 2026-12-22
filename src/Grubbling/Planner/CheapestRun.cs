namespace Grubbling.Planner;

// Finds the cheapest run that is one unbroken block of the needed length. Pure. A run cannot cross a gap in the prices,
// because the part that crosses the gap would have no price.
public static class CheapestRun
{
    // The pieces are the priced time inside the window. Returns null when no unbroken stretch of it is as long as need.
    public static TimeBlock? Find(List<PriceSlot> pieces, TimeSpan need)
    {
        var stretches = PricedStretches(pieces);
        TimeBlock? best = null;
        decimal bestCost = 0;

        foreach (var start in CandidateStarts(pieces, need))
        {
            var run = new TimeBlock(start, start + need);
            if (!InsideAStretch(stretches, run))
            {
                continue;
            }

            var cost = PriceCost.Of(pieces, run.StartUtc, run.EndUtc);

            // The starts are sorted, so a run that costs the same as the best one does not replace it. The earlier run wins.
            if (best is null || cost < bestCost)
            {
                best = run;
                bestCost = cost;
            }
        }

        return best;
    }

    // Pieces that touch are one stretch, so a run may cross the join between them.
    static List<TimeBlock> PricedStretches(List<PriceSlot> pieces)
    {
        var blocks = pieces.Select(piece => new TimeBlock(piece.StartUtc, piece.EndUtc)).ToList();
        return BlockMerge.Merge(blocks, block => block.StartUtc, block => block.EndUtc, (block, end) => block with { EndUtc = end });
    }

    static bool InsideAStretch(List<TimeBlock> stretches, TimeBlock run)
    {
        return stretches.Any(stretch => stretch.StartUtc <= run.StartUtc && run.EndUtc <= stretch.EndUtc);
    }

    // The cost of a run changes in a straight line, and it bends only when the run's start or end meets a slot edge.
    // So the cheapest run starts at one of these moments, and no other start needs checking.
    static List<DateTimeOffset> CandidateStarts(List<PriceSlot> pieces, TimeSpan need)
    {
        var starts = new SortedSet<DateTimeOffset>();
        foreach (var piece in pieces)
        {
            starts.Add(piece.StartUtc);
            starts.Add(piece.EndUtc);
            starts.Add(piece.StartUtc - need);
            starts.Add(piece.EndUtc - need);
        }

        return starts.ToList();
    }
}
