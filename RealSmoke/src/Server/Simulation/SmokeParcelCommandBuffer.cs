using System.Collections.Generic;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Deferred create/remove requests for a physics step. A stage iterating
/// <see cref="SmokeParcelStore"/> by dense index cannot create or remove a parcel mid-iteration:
/// creation grows the dense array the loop is walking, and removal swaps a later parcel into the
/// slot the loop has already passed. Queuing the request here and draining it once the sweep is
/// complete keeps structural change out of the iteration itself.
/// </summary>
public sealed class SmokeParcelCommandBuffer
{
    private readonly List<SmokeParcelState> pendingCreations = new List<SmokeParcelState>();
    private readonly List<SmokeParcelHandle> pendingRemovals = new List<SmokeParcelHandle>();

    public int PendingCreationCount => pendingCreations.Count;
    public int PendingRemovalCount => pendingRemovals.Count;

    public void QueueCreate(SmokeParcelState state)
    {
        pendingCreations.Add(state);
    }

    public void QueueRemove(SmokeParcelHandle handle)
    {
        pendingRemovals.Add(handle);
    }

    /// <summary>
    /// Applies every queued removal before any queued creation, so a slot freed this step is
    /// available to a creation queued in the same step rather than spuriously rejected for want
    /// of capacity.
    /// </summary>
    public void Drain(SmokeParcelStore store, List<SmokeParcelHandle> createdHandles)
    {
        for (int removalIndex = 0; removalIndex < pendingRemovals.Count; removalIndex++)
        {
            store.Remove(pendingRemovals[removalIndex]);
        }

        pendingRemovals.Clear();

        for (int creationIndex = 0; creationIndex < pendingCreations.Count; creationIndex++)
        {
            if (store.TryCreate(pendingCreations[creationIndex], out SmokeParcelHandle handle))
            {
                createdHandles?.Add(handle);
            }
        }

        pendingCreations.Clear();
    }
}
