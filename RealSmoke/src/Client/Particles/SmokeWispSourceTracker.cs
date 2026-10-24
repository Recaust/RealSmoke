using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace RealSmoke;

// Blocks without a block entity, such as candles, never say when they are broken or unloaded. The
// engine's particle ticks report them instead, from its particle thread, for as long as they exist
// near the player, and a block that stops being reported expires.
public sealed class SmokeWispSourceTracker
{
    public const long ExpiresAfterMilliseconds = 1500;

    private const int CoordinateBits = 26;
    private const int HeightBits = 12;
    private const long CoordinateMask = (1L << CoordinateBits) - 1;
    private const long HeightMask = (1L << HeightBits) - 1;

    private readonly ConcurrentDictionary<long, TrackedSource> trackedByKey = new();
    private readonly ConcurrentQueue<TrackedSource> newlyTracked = new();
    private readonly List<TrackedSource> visible = new();

    public int VisibleCount => visible.Count;

    public static long KeyFor(int x, int y, int z) =>
        ((x & CoordinateMask) << (CoordinateBits + HeightBits)) | ((y & HeightMask) << CoordinateBits) | (z & CoordinateMask);

    public SmokeWispSource VisibleAt(int index) => visible[index].Source;

    public bool Refresh(long key, int blockId, long nowMilliseconds)
    {
        if (!trackedByKey.TryGetValue(key, out TrackedSource tracked) || tracked.BlockId != blockId || tracked.IsReplaced) return false;
        Volatile.Write(ref tracked.LastSeenMilliseconds, nowMilliseconds);
        return true;
    }

    public void Add(long key, int blockId, long nowMilliseconds, SmokeWispSource source)
    {
        TrackedSource tracked = new TrackedSource(key, blockId, nowMilliseconds, source);
        if (trackedByKey.TryGetValue(key, out TrackedSource replaced)) replaced.IsReplaced = true;
        trackedByKey[key] = tracked;
        newlyTracked.Enqueue(tracked);
    }

    public void Update(long nowMilliseconds)
    {
        while (newlyTracked.TryDequeue(out TrackedSource tracked)) visible.Add(tracked);

        for (int index = visible.Count - 1; index >= 0; index--)
        {
            TrackedSource tracked = visible[index];
            bool expired = nowMilliseconds - Volatile.Read(ref tracked.LastSeenMilliseconds) > ExpiresAfterMilliseconds;
            if (!tracked.IsReplaced && !expired) continue;

            trackedByKey.TryRemove(new KeyValuePair<long, TrackedSource>(tracked.Key, tracked));
            visible[index] = visible[^1];
            visible.RemoveAt(visible.Count - 1);
        }
    }

    private sealed class TrackedSource
    {
        public readonly long Key;
        public readonly int BlockId;
        public readonly SmokeWispSource Source;
        public long LastSeenMilliseconds;
        public volatile bool IsReplaced;

        public TrackedSource(long key, int blockId, long lastSeenMilliseconds, SmokeWispSource source)
        {
            Key = key;
            BlockId = blockId;
            LastSeenMilliseconds = lastSeenMilliseconds;
            Source = source;
        }
    }
}
