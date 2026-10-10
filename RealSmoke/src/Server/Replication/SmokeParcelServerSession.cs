using System.Collections.Generic;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeParcelServerSession
{
    private readonly HashSet<SmokeParcelHandle> sentParcels = new HashSet<SmokeParcelHandle>();
    private bool hasSentRevision;
    private int sentEffectiveDistance;

    public uint Revision { get; private set; }
    public int InterestCount { get; set; } = int.MaxValue;

    public bool IsInterested(SmokeParcelHandle parcel, in SmokeParcelReplicationSource state,
        double centerX, double centerY, double centerZ, double effectiveDistance)
    {
        double xDistance = state.PositionX - centerX;
        double yDistance = state.PositionY - centerY;
        double zDistance = state.PositionZ - centerZ;
        double distanceSquared = xDistance * xDistance + yDistance * yDistance + zDistance * zDistance;
        return SmokeParcelInterest.Contains(distanceSquared, effectiveDistance, sentParcels.Contains(parcel));
    }

    public void RetainInterest(
        double centerX,
        double centerY,
        double centerZ,
        double effectiveDistance,
        List<SmokeParcelHandle> parcels,
        List<SmokeParcelReplicationSource> states)
    {
        int retainedCount = 0;
        for (int parcelIndex = 0; parcelIndex < parcels.Count; parcelIndex++)
        {
            SmokeParcelReplicationSource state = states[parcelIndex];
            if (!IsInterested(parcels[parcelIndex], state, centerX, centerY, centerZ, effectiveDistance))
            {
                continue;
            }

            parcels[retainedCount] = parcels[parcelIndex];
            states[retainedCount] = state;
            retainedCount++;
        }

        parcels.RemoveRange(retainedCount, parcels.Count - retainedCount);
        states.RemoveRange(retainedCount, states.Count - retainedCount);
    }

    public bool BeginRevision(List<SmokeParcelHandle> parcels, int effectiveDistance)
    {
        bool clientAlreadyEmpty = hasSentRevision && sentParcels.Count == 0 && sentEffectiveDistance == effectiveDistance;
        if (clientAlreadyEmpty && parcels.Count == 0) return false;

        sentParcels.Clear();
        for (int parcelIndex = 0; parcelIndex < parcels.Count; parcelIndex++)
        {
            sentParcels.Add(parcels[parcelIndex]);
        }

        Revision++;
        hasSentRevision = true;
        sentEffectiveDistance = effectiveDistance;
        return true;
    }
}
