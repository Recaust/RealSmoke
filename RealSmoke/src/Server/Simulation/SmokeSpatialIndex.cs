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
    private readonly Dictionary<BucketPosition, List<SmokeParcelHandle>> buckets = new Dictionary<BucketPosition, List<SmokeParcelHandle>>();
    private readonly List<List<SmokeParcelHandle>> recycledBuckets = new List<List<SmokeParcelHandle>>();
    private readonly Dictionary<BucketPosition, float> amountsByBucket = new Dictionary<BucketPosition, float>();

    public void Rebuild(SmokeParcelStore store)
    {
        foreach (List<SmokeParcelHandle> bucket in buckets.Values)
        {
            bucket.Clear();
            recycledBuckets.Add(bucket);
        }

        buckets.Clear();
        amountsByBucket.Clear();
        for (int denseIndex = 0; denseIndex < store.Count; denseIndex++)
        {
            SmokeParcelHandle handle = store.GetHandleAtDenseIndex(denseIndex);
            store.GetPosition(denseIndex, out double x, out double y, out double z);
            BucketPosition position = GetBucketPosition(x, y, z);
            if (!buckets.TryGetValue(position, out List<SmokeParcelHandle> bucket))
            {
                bucket = RentBucket();
                buckets.Add(position, bucket);
            }

            bucket.Add(handle);
            CollectionsMarshal.GetValueRefOrAddDefault(amountsByBucket, position, out _) += store.Amounts[denseIndex];
        }
    }

    public float AmountInCell(int x, int y, int z)
    {
        return amountsByBucket.GetValueOrDefault(new BucketPosition(x, y, z));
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
                        if (buckets.TryGetValue(new BucketPosition(x, y, z), out List<SmokeParcelHandle> bucket))
                        {
                            AddRangeMatches(store, bucket, center, horizontalRangeSquared, verticalRange, results, ref parcelCandidates);
                        }
                    }
                }
            }
        }
        else
        {
            foreach (KeyValuePair<BucketPosition, List<SmokeParcelHandle>> entry in buckets)
            {
                bucketProbes++;
                if (entry.Key.IsWithin(minimum, maximum))
                {
                    AddRangeMatches(store, entry.Value, center, horizontalRangeSquared, verticalRange, results, ref parcelCandidates);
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
        foreach (KeyValuePair<BucketPosition, List<SmokeParcelHandle>> entry in buckets)
        {
            if (!SmokeSlowWorkSchedule.IsDue(entry.Key.X, entry.Key.Y, entry.Key.Z, stepIndex)) continue;

            VisitPairsWithinBucket(store, entry.Value, radiusSquared, visitor);
            VisitPairsInNeighboringBuckets(store, entry.Key, entry.Value, radiusSquared, visitor);
        }
    }

    private List<SmokeParcelHandle> RentBucket()
    {
        int recycledIndex = recycledBuckets.Count - 1;
        if (recycledIndex < 0)
        {
            return new List<SmokeParcelHandle>();
        }

        List<SmokeParcelHandle> bucket = recycledBuckets[recycledIndex];
        recycledBuckets.RemoveAt(recycledIndex);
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

                    BucketPosition neighborPosition = new BucketPosition(origin.X + xOffset, origin.Y + yOffset, origin.Z + zOffset);
                    if (!buckets.TryGetValue(neighborPosition, out List<SmokeParcelHandle> neighborBucket))
                    {
                        continue;
                    }

                    foreach (SmokeParcelHandle first in originBucket)
                    {
                        foreach (SmokeParcelHandle second in neighborBucket)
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

    private readonly struct BucketPosition : IEquatable<BucketPosition>
    {
        public int X { get; }
        public int Y { get; }
        public int Z { get; }

        public BucketPosition(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public bool Equals(BucketPosition other)
        {
            return X == other.X && Y == other.Y && Z == other.Z;
        }

        public override bool Equals(object obj)
        {
            return obj is BucketPosition other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(X, Y, Z);
        }

        public bool IsWithin(BucketPosition minimum, BucketPosition maximum)
        {
            return X >= minimum.X && X <= maximum.X
                && Y >= minimum.Y && Y <= maximum.Y
                && Z >= minimum.Z && Z <= maximum.Z;
        }
    }
}
