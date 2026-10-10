using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Cell readings kept for as long as smoke reads them, and read again only when the engine reports
/// that their block changed. Reports may arrive on any thread and take effect on the next step. A
/// single reported block whose reading is unchanged is not passed on, so a block entity marking
/// itself dirty every tick, as a burning firepit does, disturbs nothing around it. A changed one
/// is re-read with its neighbors: a door's upper half reads the block entity of its lower half.
/// </summary>
public sealed class SmokeCellCache
{
    // ponytail: covers vanilla doors and gates (2 wide, 4 tall); larger multiblocks need part offsets.
    private const int MultiblockHorizontalReach = 1;
    private const int MultiblockVerticalReach = 3;

    private readonly Func<int, int, int, SmokeCell> readCell;
    private readonly BlockCohortCache<SmokeCell> cells;
    private readonly ConcurrentQueue<BlockBox> reportedBoxes = new ConcurrentQueue<BlockBox>();
    private readonly HashSet<BlockBox> boxesThisStep = new HashSet<BlockBox>();

    public SmokeCellCache(Func<int, int, int, SmokeCell> readCell,
        int lifetimeSteps = BlockCohortCache<SmokeCell>.VisitIntervalSteps, int phaseOffset = 0)
    {
        this.readCell = readCell ?? throw new ArgumentNullException(nameof(readCell));
        cells = new BlockCohortCache<SmokeCell>(visitIntervalSteps: lifetimeSteps, phaseOffset: phaseOffset);
        Changes = new SmokeBlockChanges(lifetimeSteps);
    }

    public SmokeBlockChanges Changes { get; }
    public int Count => cells.Count;

    public void Report(BlockBox box) => reportedBoxes.Enqueue(box);

    public void BeginStep()
    {
        Changes.BeginStep();
        while (reportedBoxes.TryDequeue(out BlockBox box))
        {
            if (boxesThisStep.Add(box)) Apply(box);
        }

        boxesThisStep.Clear();
        cells.BeginStep();
    }

    public SmokeCell CellAt(int x, int y, int z)
    {
        if (cells.TryGet(x, y, z, out SmokeCell cell)) return cell;

        cell = readCell(x, y, z);
        cells.Add(x, y, z, cell);
        return cell;
    }

    private void Apply(BlockBox box)
    {
        if (!box.IsSingleBlock)
        {
            cells.RemoveWithin(box);
            Changes.Add(box);
            return;
        }

        if (cells.TryPeek(box.MinX, box.MinY, box.MinZ, out SmokeCell cached)
            && cached.ReadsSameAs(readCell(box.MinX, box.MinY, box.MinZ)))
        {
            return;
        }

        BlockBox multiblockReach = box.Grown(MultiblockHorizontalReach, MultiblockVerticalReach);
        cells.RemoveWithin(multiblockReach);
        Changes.Add(multiblockReach);
    }
}
