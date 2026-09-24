namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Dissipation and spreading are random rolls tuned for the slow cadence, so each parcel takes
/// them once per slow interval. Parcels are spread across the physics steps of that interval by
/// slot, which is stable across swap-removal where a dense index is not.
/// </summary>
public static class SmokeSlowWorkSchedule
{
    public const int CohortCount = SmokeController.SlowStepMilliseconds / SmokeController.PhysicsStepMilliseconds;

    public static bool IsDue(SmokeParcelHandle parcel, long physicsStepIndex) => IsDue(parcel.SlotId, physicsStepIndex);

    public static bool IsDue(uint slotId, long physicsStepIndex)
    {
        return slotId % CohortCount == (ulong)physicsStepIndex % CohortCount;
    }
}
