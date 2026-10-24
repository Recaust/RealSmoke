using System;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Dissipation and spreading are random rolls tuned for the slow cadence, so each parcel takes
/// them once per slow interval. Parcels are spread across the physics steps of that interval by
/// slot, which is stable across swap-removal where a dense index is not. Work belonging to a block
/// rather than a parcel is spread by the block's hash.
/// </summary>
public static class SmokeSlowWorkSchedule
{
    public const int SliceCount = SmokeController.SlowStepMilliseconds / SmokeController.PhysicsStepMilliseconds;

    public static bool IsDue(SmokeParcelHandle parcel, long physicsStepIndex) => IsDue(parcel.SlotId, physicsStepIndex);

    public static bool IsDue(int blockX, int blockY, int blockZ, long physicsStepIndex) =>
        IsDue(BlockHash.Of(blockX, blockY, blockZ), physicsStepIndex);

    public static bool IsDue(uint slotId, long physicsStepIndex)
    {
        return slotId % SliceCount == (ulong)physicsStepIndex % SliceCount;
    }
}

/// <summary>
/// A physics step's parcels are moved across several ticks rather than on one, each parcel always in
/// the same slice. Slices are chosen past the slow-work slice, so a step's slow work is shared
/// across its slices too rather than landing on whichever slice matched it.
/// </summary>
public static class SmokeStepSlices
{
    public const int SliceCount = 5;
    public const int SliceMilliseconds = SmokeController.PhysicsStepMilliseconds / SliceCount;

    public static bool IsDue(uint slotId, int slice) =>
        slotId / SmokeSlowWorkSchedule.SliceCount % SliceCount == slice;
}

/// <summary>
/// Block cache upkeep is one pass per cache, and running them all on the step's opening slice would
/// put every cache's eviction on one server frame. Passes are declared with each cache ahead of the
/// caches that read it, and are assigned to slices in that order, so a step still ages a cache after
/// its sources. Passes beyond one per slice share the opening slice, which carries the cheapest of
/// them.
/// </summary>
public static class SmokeCacheUpkeepSlices
{
    public static int SliceOfPass(int passCount, int pass, int sliceCount)
    {
        if (sliceCount < 1) throw new ArgumentOutOfRangeException(nameof(sliceCount));
        if (pass < 0 || pass >= passCount) throw new ArgumentOutOfRangeException(nameof(pass));

        int passesSharingOpeningSlice = Math.Max(0, passCount - sliceCount);
        return Math.Min(Math.Max(0, pass - passesSharingOpeningSlice), sliceCount - 1);
    }
}
