using System;
using System.Collections.Generic;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeParcelNearestSelector
{
    private readonly Comparison<int> nearestFirst;
    private double[] distancesSquared = Array.Empty<double>();
    private int[] rankedIndices = Array.Empty<int>();
    private SmokeParcelHandle[] rankedParcels = Array.Empty<SmokeParcelHandle>();
    private SmokeParcelReplicationSource[] rankedSources = Array.Empty<SmokeParcelReplicationSource>();
    private List<SmokeParcelHandle> rankingParcels;

    public SmokeParcelNearestSelector()
    {
        nearestFirst = CompareNearestFirst;
    }

    public void SortNearestFirst(
        List<SmokeParcelHandle> parcels,
        List<SmokeParcelReplicationSource> sources,
        double centerX,
        double centerY,
        double centerZ,
        int limit)
    {
        if (parcels.Count != sources.Count)
        {
            throw new ArgumentException("Parcel handles and sources must have matching counts.");
        }

        int parcelCount = parcels.Count;
        bool isUncapped = limit <= 0;
        int keptCount = isUncapped ? parcelCount : Math.Min(limit, parcelCount);
        EnsureCapacity(parcelCount);
        for (int parcelIndex = 0; parcelIndex < parcelCount; parcelIndex++)
        {
            distancesSquared[parcelIndex] = FiniteDistanceSquaredOrInfinity(sources[parcelIndex], centerX, centerY, centerZ);
            rankedIndices[parcelIndex] = parcelIndex;
        }

        rankingParcels = parcels;
        rankedIndices.AsSpan(0, parcelCount).Sort(nearestFirst);
        rankingParcels = null;
        for (int rank = 0; rank < keptCount; rank++)
        {
            rankedParcels[rank] = parcels[rankedIndices[rank]];
            rankedSources[rank] = sources[rankedIndices[rank]];
        }

        for (int rank = 0; rank < keptCount; rank++)
        {
            parcels[rank] = rankedParcels[rank];
            sources[rank] = rankedSources[rank];
        }

        parcels.RemoveRange(keptCount, parcelCount - keptCount);
        sources.RemoveRange(keptCount, parcelCount - keptCount);
    }

    private int CompareNearestFirst(int first, int second)
    {
        int distanceOrder = distancesSquared[first].CompareTo(distancesSquared[second]);
        if (distanceOrder != 0) return distanceOrder;
        SmokeParcelHandle firstParcel = rankingParcels[first];
        SmokeParcelHandle secondParcel = rankingParcels[second];
        int slotOrder = firstParcel.SlotId.CompareTo(secondParcel.SlotId);
        return slotOrder != 0 ? slotOrder : firstParcel.Generation.CompareTo(secondParcel.Generation);
    }

    private static double FiniteDistanceSquaredOrInfinity(
        in SmokeParcelReplicationSource source, double centerX, double centerY, double centerZ)
    {
        double xDistance = source.PositionX - centerX;
        double yDistance = source.PositionY - centerY;
        double zDistance = source.PositionZ - centerZ;
        double distanceSquared = xDistance * xDistance + yDistance * yDistance + zDistance * zDistance;
        return double.IsFinite(distanceSquared) ? distanceSquared : double.PositiveInfinity;
    }

    private void EnsureCapacity(int parcelCount)
    {
        if (distancesSquared.Length >= parcelCount) return;
        distancesSquared = new double[parcelCount];
        rankedIndices = new int[parcelCount];
        rankedParcels = new SmokeParcelHandle[parcelCount];
        rankedSources = new SmokeParcelReplicationSource[parcelCount];
    }
}
