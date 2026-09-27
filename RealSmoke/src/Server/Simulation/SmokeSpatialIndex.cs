using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

public readonly struct SmokeSpatialQueryMetrics
{
    public SmokeSpatialQueryMetrics(long bucketProbes, long parcelCandidates, int results)
    {
        BucketProbes = bucketProbes;
        ParcelCandidates = parcelCandidates;
        Results = results;
    }

    public long BucketProbes { get; }
    public long ParcelCandidates { get; }
    public int Results { get; }
}

public sealed class SmokeSpatialIndex
{
    // One block, so a bucket is exactly a block cell; AmountInCell depends on that.
    private const double BucketEdge = 1.0;
    // Cleared and refilled every rebuild rather than kept, so buckets enumerate in the order their
    // first parcel was stored and the pairs visited each step do not depend on earlier steps.
    private readonly Dictionary<long, Bucket> buckets = new Dictionary<long, Bucket>();
    private readonly List<Bucket> bucketPool = new List<Bucket>();
    private int rentedBucketCount;

    public void Rebuild(SmokeParcelStore store)
    {
        Clear();
        for (int denseIndex = 0; denseIndex < store.Count; denseIndex++)
        {
            Insert(store, denseIndex, store.GetHandleAtDenseIndex(denseIndex));
        }
    }

    public void Clear()
    {
        buckets.Clear();
        rentedBucketCount = 0;
    }

    public void Add(SmokeParcelStore store, SmokeParcelHandle handle)
    {
        if (store.TryGetDenseIndex(handle, out int denseIndex)) Insert(store, denseIndex, handle);
    }

    public float AmountInCell(int x, int y, int z)
    {
        return buckets.TryGetValue(BlockKey.Of(x, y, z), out Bucket bucket) ? bucket.Amount : 0;
    }

    public void QueryRange(
        SmokeParcelStore store,
        Vec3d center,
        double horizontalRange,
        double verticalRange,
        List<SmokeParcelHandle> results)
    {
        QueryRange(store, center, horizontalRange, verticalRange, results, out _);
    }

    public void QueryRange(
        SmokeParcelStore store,
        Vec3d center,
        double horizontalRange,
        double verticalRange,
        List<SmokeParcelHandle> results,
        out SmokeSpatialQueryMetrics metrics)
    {
        if (horizontalRange < 0 || verticalRange < 0)
        {
            throw new ArgumentOutOfRangeException(horizontalRange < 0 ? nameof(horizontalRange) : nameof(verticalRange));
        }

        results.Clear();
        double horizontalRangeSquared = horizontalRange * horizontalRange;
        BucketPosition minimum = GetBucketPosition(
            center.X - horizontalRange,
            center.Y - verticalRange,
            center.Z - horizontalRange);
        BucketPosition maximum = GetBucketPosition(
            center.X + horizontalRange,
            center.Y + verticalRange,
            center.Z + horizontalRange);
        long bucketProbes = 0;
        long parcelCandidates = 0;
        if (CoordinateVolume(minimum, maximum) <= buckets.Count)
        {
            for (int x = minimum.X; x <= maximum.X; x++)
            {
                for (int y = minimum.Y; y <= maximum.Y; y++)
                {
                    for (int z = minimum.Z; z <= maximum.Z; z++)
                    {
                        bucketProbes++;
                        if (buckets.TryGetValue(BlockKey.Of(x, y, z), out Bucket bucket))
                        {
                            AddRangeMatches(store, bucket.Parcels, center, horizontalRangeSquared, verticalRange, results, ref parcelCandidates);
                        }
                    }
                }
            }
        }
        else
        {
            foreach (Bucket bucket in buckets.Values)
            {
                bucketProbes++;
                if (bucket.Position.IsWithin(minimum, maximum))
                {
                    AddRangeMatches(store, bucket.Parcels, center, horizontalRangeSquared, verticalRange, results, ref parcelCandidates);
                }
            }
        }

        metrics = new SmokeSpatialQueryMetrics(bucketProbes, parcelCandidates, results.Count);
    }

    /// <summary>
    /// Visits the pairs within <paramref name="radius"/> whose first parcel's bucket is due at this
    /// step, so over one slow interval every pair is visited once and no step visits them all.
    /// </summary>
    public void ForEachNearbyPairDueAt(SmokeParcelStore store, double radius, long stepIndex,
        Action<SmokeParcelHandle, SmokeParcelHandle> visitor)
    {
        if (radius < 0 || radius > BucketEdge)
        {
            throw new ArgumentOutOfRangeException(nameof(radius));
        }

        double radiusSquared = radius * radius;
        foreach (Bucket bucket in buckets.Values)
        {
            BucketPosition position = bucket.Position;
            if (!SmokeSlowWorkSchedule.IsDue(position.X, position.Y, position.Z, stepIndex)) continue;

            VisitPairsWithinBucket(store, bucket.Parcels, radiusSquared, visitor);
            VisitPairsInNeighboringBuckets(store, position, bucket.Parcels, radiusSquared, visitor);
        }
    }

    private void Insert(SmokeParcelStore store, int denseIndex, SmokeParcelHandle handle)
    {
        store.GetPosition(denseIndex, out double x, out double y, out double z);
        BucketPosition position = GetBucketPosition(x, y, z);
        ref Bucket bucket = ref CollectionsMarshal.GetValueRefOrAddDefault(buckets, position.Key, out bool exists);
        if (!exists) bucket = RentBucket(position);

        bucket.Parcels.Add(handle);
        bucket.Amount += store.Amounts[denseIndex];
    }

    private Bucket RentBucket(BucketPosition position)
    {
        if (rentedBucketCount == bucketPool.Count) bucketPool.Add(new Bucket());

        Bucket bucket = bucketPool[rentedBucketCount++];
        bucket.Parcels.Clear();
        bucket.Amount = 0;
        bucket.Position = position;
        return bucket;
    }

    private static void AddRangeMatches(
        SmokeParcelStore store,
        List<SmokeParcelHandle> bucket,
        Vec3d center,
        double horizontalRangeSquared,
        double verticalRange,
        List<SmokeParcelHandle> results,
        ref long parcelCandidates)
    {
        parcelCandidates += bucket.Count;
        foreach (SmokeParcelHandle handle in bucket)
        {
            if (store.TryGetPosition(handle, out double parcelX, out double parcelY, out double parcelZ)
                && HorizontalDistanceSquared(center.X, center.Z, parcelX, parcelZ) <= horizontalRangeSquared
                && Math.Abs(parcelY - center.Y) <= verticalRange)
            {
                results.Add(handle);
            }
        }
    }

    private static double CoordinateVolume(BucketPosition minimum, BucketPosition maximum)
    {
        return ((double)maximum.X - minimum.X + 1)
            * ((double)maximum.Y - minimum.Y + 1)
            * ((double)maximum.Z - minimum.Z + 1);
    }

    private void VisitPairsWithinBucket(SmokeParcelStore store, List<SmokeParcelHandle> bucket, double radiusSquared, Action<SmokeParcelHandle, SmokeParcelHandle> visitor)
    {
        for (int firstIndex = 0; firstIndex < bucket.Count; firstIndex++)
        {
            for (int secondIndex = firstIndex + 1; secondIndex < bucket.Count; secondIndex++)
            {
                VisitPairIfNearby(store, bucket[firstIndex], bucket[secondIndex], radiusSquared, visitor);
            }
        }
    }

    private void VisitPairsInNeighboringBuckets(SmokeParcelStore store, BucketPosition origin, List<SmokeParcelHandle> originBucket, double radiusSquared, Action<SmokeParcelHandle, SmokeParcelHandle> visitor)
    {
        for (int xOffset = 0; xOffset <= 1; xOffset++)
        {
            for (int yOffset = -1; yOffset <= 1; yOffset++)
            {
                for (int zOffset = -1; zOffset <= 1; zOffset++)
                {
                    if (xOffset == 0 && yOffset < 0 || xOffset == 0 && yOffset == 0 && zOffset <= 0)
                    {
                        continue;
                    }

                    long neighborKey = BlockKey.Of(origin.X + xOffset, origin.Y + yOffset, origin.Z + zOffset);
                    if (!buckets.TryGetValue(neighborKey, out Bucket neighborBucket))
                    {
                        continue;
                    }

                    foreach (SmokeParcelHandle first in originBucket)
                    {
                        foreach (SmokeParcelHandle second in neighborBucket.Parcels)
                        {
                            VisitPairIfNearby(store, first, second, radiusSquared, visitor);
                        }
                    }
                }
            }
        }
    }

    private static void VisitPairIfNearby(SmokeParcelStore store, SmokeParcelHandle first, SmokeParcelHandle second, double radiusSquared, Action<SmokeParcelHandle, SmokeParcelHandle> visitor)
    {
        if (store.TryGetPosition(first, out double firstX, out double firstY, out double firstZ)
            && store.TryGetPosition(second, out double secondX, out double secondY, out double secondZ)
            && DistanceSquared(firstX, firstY, firstZ, secondX, secondY, secondZ) <= radiusSquared)
        {
            visitor(first, second);
        }
    }

    private static BucketPosition GetBucketPosition(double x, double y, double z)
    {
        return new BucketPosition(
            (int)Math.Floor(x / BucketEdge),
            (int)Math.Floor(y / BucketEdge),
            (int)Math.Floor(z / BucketEdge));
    }

    private static double DistanceSquared(double firstX, double firstY, double firstZ, double secondX, double secondY, double secondZ)
    {
        double x = firstX - secondX;
        double y = firstY - secondY;
        double z = firstZ - secondZ;
        return x * x + y * y + z * z;
    }

    private static double HorizontalDistanceSquared(double firstX, double firstZ, double secondX, double secondZ)
    {
        double x = firstX - secondX;
        double z = firstZ - secondZ;
        return x * x + z * z;
    }

    private sealed class Bucket
    {
        public readonly List<SmokeParcelHandle> Parcels = new List<SmokeParcelHandle>();
        public BucketPosition Position;
        public float Amount;
    }

    private readonly struct BucketPosition
    {
        public int X { get; }
        public int Y { get; }
        public int Z { get; }
        public long Key => BlockKey.Of(X, Y, Z);

        public BucketPosition(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool IsWithin(BucketPosition minimum, BucketPosition maximum)
        {
            return X >= minimum.X && X <= maximum.X
                && Y >= minimum.Y && Y <= maximum.Y
                && Z >= minimum.Z && Z <= maximum.Z;
        }
    }
}
