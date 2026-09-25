using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace RealSmoke;

// Blocks without a block entity, such as candles, never say when they are broken or unloaded. The
// engine's particle ticks sight them instead, from its particle thread, for as long as they exist
// near the player, and a block that stops being sighted is forgotten.
public sealed class SmokeWispSightings
{
    public const long ForgottenAfterMilliseconds = 1500;

    private const int CoordinateBits = 26;
    private const int HeightBits = 12;
    private const long CoordinateMask = (1L << CoordinateBits) - 1;
    private const long HeightMask = (1L << HeightBits) - 1;

    private readonly ConcurrentDictionary<long, Sighting> sightingByKey = new();
    private readonly ConcurrentQueue<Sighting> newSightings = new();
    private readonly List<Sighting> visible = new();

    public int VisibleCount => visible.Count;

    public static long KeyFor(int x, int y, int z) =>
        ((x & CoordinateMask) << (CoordinateBits + HeightBits)) | ((y & HeightMask) << CoordinateBits) | (z & CoordinateMask);

    public SmokeWispSource VisibleAt(int index) => visible[index].Source;

    public bool Refresh(long key, int blockId, long nowMilliseconds)
    {
        if (!sightingByKey.TryGetValue(key, out Sighting sighting) || sighting.BlockId != blockId || sighting.IsRetired) return false;
        Volatile.Write(ref sighting.LastSeenMilliseconds, nowMilliseconds);
        return true;
    }

    public void Add(long key, int blockId, long nowMilliseconds, SmokeWispSource source)
    {
        Sighting sighting = new Sighting(key, blockId, nowMilliseconds, source);
        if (sightingByKey.TryGetValue(key, out Sighting replaced)) replaced.IsRetired = true;
        sightingByKey[key] = sighting;
        newSightings.Enqueue(sighting);
    }

    public void Update(long nowMilliseconds)
    {
        while (newSightings.TryDequeue(out Sighting sighting)) visible.Add(sighting);

        for (int index = visible.Count - 1; index >= 0; index--)
        {
            Sighting sighting = visible[index];
            bool forgotten = nowMilliseconds - Volatile.Read(ref sighting.LastSeenMilliseconds) > ForgottenAfterMilliseconds;
            if (!sighting.IsRetired && !forgotten) continue;

            sightingByKey.TryRemove(new KeyValuePair<long, Sighting>(sighting.Key, sighting));
            visible[index] = visible[^1];
            visible.RemoveAt(visible.Count - 1);
        }
    }

    private sealed class Sighting
    {
        public readonly long Key;
        public readonly int BlockId;
        public readonly SmokeWispSource Source;
        public long LastSeenMilliseconds;
        public volatile bool IsRetired;

        public Sighting(long key, int blockId, long lastSeenMilliseconds, SmokeWispSource source)
        {
            Key = key;
            BlockId = blockId;
            LastSeenMilliseconds = lastSeenMilliseconds;
            Source = source;
        }
    }
}
