namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Dissipation and spreading are random rolls tuned for the slow cadence, so each parcel takes
/// them once per slow interval. Parcels are spread across the physics steps of that interval by
/// slot, which is stable across swap-removal where a dense index is not. Work belonging to a block
/// rather than a parcel is spread by the block's hash.
/// </summary>
public static class SmokeSlowWorkSchedule
{
    public const int CohortCount = SmokeController.SlowStepMilliseconds / SmokeController.PhysicsStepMilliseconds;

    public static bool IsDue(SmokeParcelHandle parcel, long physicsStepIndex) => IsDue(parcel.SlotId, physicsStepIndex);

    public static bool IsDue(int blockX, int blockY, int blockZ, long physicsStepIndex) =>
        IsDue(BlockHash.Of(blockX, blockY, blockZ), physicsStepIndex);

    public static bool IsDue(uint slotId, long physicsStepIndex)
    {
        return slotId % CohortCount == (ulong)physicsStepIndex % CohortCount;
    }
}

/// <summary>
/// A physics step's parcels are moved across several ticks rather than on one, each parcel always in
/// the same slice. Slices are chosen past the slow-work cohort, so a step's slow work is shared
/// across its slices too rather than landing on whichever slice matched it.
/// </summary>
public static class SmokeStepSlices
{
    public const int SliceCount = 5;
    public const int SliceMilliseconds = SmokeController.PhysicsStepMilliseconds / SliceCount;

    public static bool IsDue(uint slotId, int slice) =>
        slotId / SmokeSlowWorkSchedule.CohortCount % SliceCount == slice;
}
