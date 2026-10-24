using System.Collections.Generic;
using Vintagestory.API.MathTools;
using RealSmoke;

namespace RealSmoke.Tests;

public class SmokeWispSourceTrackerTest
{
    private const int CandleBlockId = 10;
    private const int BiggerBunchBlockId = 11;
    private const long Start = 1000;
    private static readonly long ExpiresAfter = SmokeWispSourceTracker.ExpiresAfterMilliseconds;

    [Fact]
    public void A_reported_block_is_drawn()
    {
        SmokeWispSourceTracker tracker = new SmokeWispSourceTracker();
        SmokeWispSource source = Source();

        tracker.Add(Key(1), CandleBlockId, Start, source);
        tracker.Update(Start);

        Assert.Equal([source], Visible(tracker));
    }

    [Fact]
    public void A_block_no_longer_reported_expires()
    {
        SmokeWispSourceTracker tracker = new SmokeWispSourceTracker();
        tracker.Add(Key(1), CandleBlockId, Start, Source());

        tracker.Update(Start + ExpiresAfter + 1);

        Assert.Empty(Visible(tracker));
        Assert.False(tracker.Refresh(Key(1), CandleBlockId, Start + ExpiresAfter + 1));
    }

    [Fact]
    public void Reporting_again_keeps_a_block_drawn_without_replacing_it()
    {
        SmokeWispSourceTracker tracker = new SmokeWispSourceTracker();
        SmokeWispSource source = Source();
        tracker.Add(Key(1), CandleBlockId, Start, source);

        for (long now = Start; now < Start + 4 * ExpiresAfter; now += ExpiresAfter / 2)
        {
            Assert.True(tracker.Refresh(Key(1), CandleBlockId, now));
            tracker.Update(now);
        }

        Assert.Equal([source], Visible(tracker));
    }

    [Fact]
    public void A_changed_block_replaces_its_wisps_at_once_rather_than_doubling_them()
    {
        SmokeWispSourceTracker tracker = new SmokeWispSourceTracker();
        SmokeWispSource fewerCandles = Source();
        SmokeWispSource moreCandles = Source();
        tracker.Add(Key(1), CandleBlockId, Start, fewerCandles);
        tracker.Update(Start);

        Assert.False(tracker.Refresh(Key(1), BiggerBunchBlockId, Start + 1));
        tracker.Add(Key(1), BiggerBunchBlockId, Start + 1, moreCandles);
        tracker.Update(Start + 1);

        Assert.Equal([moreCandles], Visible(tracker));
        Assert.True(tracker.Refresh(Key(1), BiggerBunchBlockId, Start + 2));
    }

    [Fact]
    public void Separate_blocks_are_tracked_separately()
    {
        SmokeWispSourceTracker tracker = new SmokeWispSourceTracker();
        tracker.Add(Key(1), CandleBlockId, Start, Source());
        tracker.Add(Key(2), CandleBlockId, Start, Source());
        tracker.Update(Start);

        Assert.Equal(2, tracker.VisibleCount);
    }

    [Fact]
    public void Neighboring_and_negative_positions_have_distinct_keys()
    {
        HashSet<long> keys = new HashSet<long>();
        foreach (int x in new[] { -1, 0, 1, -512000, 512000 })
        foreach (int y in new[] { 0, 1, 255 })
        foreach (int z in new[] { -1, 0, 1, -512000, 512000 })
        {
            Assert.True(keys.Add(SmokeWispSourceTracker.KeyFor(x, y, z)), $"{x}, {y}, {z} shares a key");
        }
    }

    private static long Key(int x) => SmokeWispSourceTracker.KeyFor(x, 64, 0);

    private static SmokeWispSource Source() =>
        new SmokeWispSource(new BlockPos(0), static () => true, [SmokeWispShape.Create(1, 0.4f, 0f, 0.5f, 0.3f, 0.5f)]);

    private static List<SmokeWispSource> Visible(SmokeWispSourceTracker tracker)
    {
        List<SmokeWispSource> visible = new List<SmokeWispSource>();
        for (int index = 0; index < tracker.VisibleCount; index++) visible.Add(tracker.VisibleAt(index));
        return visible;
    }
}
