using System.Collections.Generic;
using Vintagestory.API.MathTools;
using RealSmoke;

namespace RealSmoke.Tests;

public class SmokeWispSightingsTest
{
    private const int CandleBlockId = 10;
    private const int BiggerBunchBlockId = 11;
    private const long Start = 1000;
    private static readonly long Forgotten = SmokeWispSightings.ForgottenAfterMilliseconds;

    [Fact]
    public void A_sighted_block_is_drawn()
    {
        SmokeWispSightings sightings = new SmokeWispSightings();
        SmokeWispSource source = Source();

        sightings.Add(Key(1), CandleBlockId, Start, source);
        sightings.Update(Start);

        Assert.Equal([source], Visible(sightings));
    }

    [Fact]
    public void A_block_no_longer_sighted_is_forgotten()
    {
        SmokeWispSightings sightings = new SmokeWispSightings();
        sightings.Add(Key(1), CandleBlockId, Start, Source());

        sightings.Update(Start + Forgotten + 1);

        Assert.Empty(Visible(sightings));
        Assert.False(sightings.Refresh(Key(1), CandleBlockId, Start + Forgotten + 1));
    }

    [Fact]
    public void Resighting_keeps_a_block_drawn_without_replacing_it()
    {
        SmokeWispSightings sightings = new SmokeWispSightings();
        SmokeWispSource source = Source();
        sightings.Add(Key(1), CandleBlockId, Start, source);

        for (long now = Start; now < Start + 4 * Forgotten; now += Forgotten / 2)
        {
            Assert.True(sightings.Refresh(Key(1), CandleBlockId, now));
            sightings.Update(now);
        }

        Assert.Equal([source], Visible(sightings));
    }

    [Fact]
    public void A_changed_block_replaces_its_wisps_at_once_rather_than_doubling_them()
    {
        SmokeWispSightings sightings = new SmokeWispSightings();
        SmokeWispSource fewerCandles = Source();
        SmokeWispSource moreCandles = Source();
        sightings.Add(Key(1), CandleBlockId, Start, fewerCandles);
        sightings.Update(Start);

        Assert.False(sightings.Refresh(Key(1), BiggerBunchBlockId, Start + 1));
        sightings.Add(Key(1), BiggerBunchBlockId, Start + 1, moreCandles);
        sightings.Update(Start + 1);

        Assert.Equal([moreCandles], Visible(sightings));
        Assert.True(sightings.Refresh(Key(1), BiggerBunchBlockId, Start + 2));
    }

    [Fact]
    public void Separate_blocks_are_tracked_separately()
    {
        SmokeWispSightings sightings = new SmokeWispSightings();
        sightings.Add(Key(1), CandleBlockId, Start, Source());
        sightings.Add(Key(2), CandleBlockId, Start, Source());
        sightings.Update(Start);

        Assert.Equal(2, sightings.VisibleCount);
    }

    [Fact]
    public void Neighbouring_and_negative_positions_have_distinct_keys()
    {
        HashSet<long> keys = new HashSet<long>();
        foreach (int x in new[] { -1, 0, 1, -512000, 512000 })
        foreach (int y in new[] { 0, 1, 255 })
        foreach (int z in new[] { -1, 0, 1, -512000, 512000 })
        {
            Assert.True(keys.Add(SmokeWispSightings.KeyFor(x, y, z)), $"{x}, {y}, {z} shares a key");
        }
    }

    private static long Key(int x) => SmokeWispSightings.KeyFor(x, 64, 0);

    private static SmokeWispSource Source() =>
        new SmokeWispSource(new BlockPos(0), static () => true, [SmokeWispShape.Create(1, 0.4f, 0f, 0.5f, 0.3f, 0.5f)]);

    private static List<SmokeWispSource> Visible(SmokeWispSightings sightings)
    {
        List<SmokeWispSource> visible = new List<SmokeWispSource>();
        for (int index = 0; index < sightings.VisibleCount; index++) visible.Add(sightings.VisibleAt(index));
        return visible;
    }
}
