using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeParcelCommands
{
    private readonly SmokeParcelStore store;

    public SmokeParcelCommands(SmokeParcelStore store)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
    }

    internal bool TryMerge(SmokeParcelHandle target, SmokeParcelHandle incoming,
        SmokeParcelState targetState, SmokeParcelState incomingState)
    {
        if (target.Equals(incoming)
            || !SmokeParcelOperations.TryMerge(targetState, incomingState, out SmokeParcelState mergedState)
            || !store.TrySet(target, mergedState))
        {
            return false;
        }

        if (store.Remove(incoming))
        {
            return true;
        }

        store.TrySet(target, targetState);
        return false;
    }

    public bool TrySplit(
        SmokeParcelHandle source,
        int requestedAmount,
        Vec3d destination,
        Vec3d destinationVelocity,
        out SmokeParcelHandle created)
    {
        created = SmokeParcelHandle.Invalid;
        if (!store.TryGet(source, out SmokeParcelState sourceState)
            || !SmokeParcelOperations.TrySplit(
                sourceState,
                requestedAmount,
                destination,
                destinationVelocity,
                out SmokeParcelState remainingState,
                out SmokeParcelState createdState))
        {
            return false;
        }

        return TryCommitSplit(source, sourceState, remainingState, createdState, out created);
    }

    /// <summary>
    /// The source is reduced before the new parcel is created because creation at the capacity
    /// limit evicts the smallest parcel, and an unreduced source must not be what it weighs.
    /// </summary>
    private bool TryCommitSplit(SmokeParcelHandle source, SmokeParcelState sourceState,
        SmokeParcelState remainingState, SmokeParcelState createdState, out SmokeParcelHandle created)
    {
        created = SmokeParcelHandle.Invalid;
        if (!store.TrySet(source, remainingState)) return false;
        if (store.TryCreate(createdState, out created)) return true;

        store.TrySet(source, sourceState);
        return false;
    }

    internal bool TryRepel(SmokeParcelHandle first, SmokeParcelHandle second,
        SmokeParcelState firstState, SmokeParcelState secondState)
    {
        if (first.Equals(second)
            || !SmokeParcelInteraction.TryRepelVelocities(firstState, secondState,
                out var firstVelocity, out var secondVelocity)
            || !store.TrySetVelocity(first, firstVelocity.X, firstVelocity.Y, firstVelocity.Z))
        {
            return false;
        }

        if (store.TrySetVelocity(second, secondVelocity.X, secondVelocity.Y, secondVelocity.Z))
        {
            return true;
        }

        store.TrySetVelocity(first, firstState.Velocity.X, firstState.Velocity.Y, firstState.Velocity.Z);
        return false;
    }

    public bool TryTransferInto(
        SmokeParcelHandle target,
        int offeredAmount,
        float temperature,
        SmokeContent arrivingContent,
        out int transferredAmount,
        out int remainingAmount)
    {
        transferredAmount = 0;
        remainingAmount = offeredAmount;
        if (!store.TryGet(target, out SmokeParcelState targetState))
        {
            return false;
        }

        SmokeParcelTransferResult transfer = SmokeParcelOperations.TransferInto(
            targetState,
            offeredAmount,
            temperature,
            arrivingContent);
        if (!store.TrySet(target, transfer.State))
        {
            return false;
        }

        transferredAmount = transfer.TransferredAmount;
        remainingAmount = transfer.RemainingAmount;
        return true;
    }
}
