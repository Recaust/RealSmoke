using System.Collections.Generic;
using Vintagestory.API.MathTools;
using RealSmoke;

namespace RealSmoke.Tests;

public class SphereParticleOcclusionCellTest
{
    public static IEnumerable<object[]> EveryNeighbourCell()
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    yield return new object[] { dx, dy, dz };
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(EveryNeighbourCell))]
    public void A_tracked_cell_has_a_bit_the_mask_can_hold(int dx, int dy, int dz)
    {
        int bit = SphereParticleOcclusion.BitFor(dx, dy, dz);

        if (bit == SphereParticleOcclusion.NoCell) return;

        Assert.InRange(bit, 0, SphereParticleOcclusion.TrackedCellCount - 1);
    }

    [Fact]
    public void Every_face_and_edge_neighbour_gets_a_bit_of_its_own()
    {
        HashSet<int> seen = new HashSet<int>();
        int tracked = 0;

        foreach (object[] cell in EveryNeighbourCell())
        {
            int bit = SphereParticleOcclusion.BitFor((int)cell[0], (int)cell[1], (int)cell[2]);
            if (bit == SphereParticleOcclusion.NoCell) continue;

            tracked++;
            Assert.True(seen.Add(bit), $"cell {cell[0]},{cell[1]},{cell[2]} reuses bit {bit}");
        }

        Assert.Equal(SphereParticleOcclusion.TrackedCellCount, tracked);
    }

    [Fact]
    public void The_particles_own_cell_is_not_tracked_because_a_puff_inside_a_block_is_killed_instead()
    {
        Assert.Equal(SphereParticleOcclusion.NoCell, SphereParticleOcclusion.BitFor(0, 0, 0));
    }

    [Fact]
    public void A_corner_neighbour_is_left_untracked_so_the_mask_stays_inside_a_floats_mantissa()
    {
        Assert.Equal(SphereParticleOcclusion.NoCell, SphereParticleOcclusion.BitFor(1, 1, 1));
        Assert.Equal(SphereParticleOcclusion.NoCell, SphereParticleOcclusion.BitFor(-1, 1, -1));
    }

    [Fact]
    public void A_cell_beyond_the_neighbourhood_is_refused_rather_than_folded_onto_one_inside_it()
    {
        Assert.Equal(SphereParticleOcclusion.NoCell, SphereParticleOcclusion.BitFor(2, 0, 0));
        Assert.Equal(SphereParticleOcclusion.NoCell, SphereParticleOcclusion.BitFor(0, -3, 1));
    }
}

public class SphereParticleOcclusionMaskTest
{
    [Fact]
    public void A_cell_marked_solid_reads_back_as_solid()
    {
        int mask = SphereParticleOcclusion.WithSolid(0, 0, 1, 0);

        Assert.True(SphereParticleOcclusion.IsSolid(mask, 0, 1, 0));
    }

    [Fact]
    public void Marking_one_cell_leaves_every_other_cell_open()
    {
        int mask = SphereParticleOcclusion.WithSolid(0, 0, 1, 0);

        Assert.False(SphereParticleOcclusion.IsSolid(mask, 0, -1, 0));
        Assert.False(SphereParticleOcclusion.IsSolid(mask, 1, 0, 0));
        Assert.False(SphereParticleOcclusion.IsSolid(mask, 1, 1, 0));
    }

    [Fact]
    public void An_untracked_cell_never_reads_as_solid_so_smoke_is_never_clipped_by_guesswork()
    {
        int everyBit = ~0;

        Assert.False(SphereParticleOcclusion.IsSolid(everyBit, 0, 0, 0));
        Assert.False(SphereParticleOcclusion.IsSolid(everyBit, 1, 1, 1));
        Assert.False(SphereParticleOcclusion.IsSolid(everyBit, 0, 5, 0));
    }

    [Fact]
    public void Marking_an_untracked_cell_changes_nothing_rather_than_corrupting_the_mask()
    {
        Assert.Equal(0, SphereParticleOcclusion.WithSolid(0, 0, 0, 0));
        Assert.Equal(0, SphereParticleOcclusion.WithSolid(0, 1, 1, 1));
        Assert.Equal(0, SphereParticleOcclusion.WithSolid(0, 9, 0, 0));
    }

    // The mask rides in a float instance attribute, and a float carries integers exactly only up to
    // its 24 bit mantissa. A mask that rounded on the way to the shader would clip the wrong cells.
    [Fact]
    public void A_full_mask_survives_the_float_it_is_carried_to_the_shader_in()
    {
        int full = 0;

        foreach (object[] cell in SphereParticleOcclusionCellTest.EveryNeighbourCell())
        {
            full = SphereParticleOcclusion.WithSolid(full, (int)cell[0], (int)cell[1], (int)cell[2]);
        }

        float carried = SphereParticleOcclusion.EncodeMask(full);

        Assert.Equal(full, SphereParticleOcclusion.DecodeMask(carried));
    }

    [Fact]
    public void An_empty_mask_carries_nothing_across_rather_than_clipping_everything()
    {
        Assert.Equal(0, SphereParticleOcclusion.DecodeMask(SphereParticleOcclusion.EncodeMask(0)));
    }
}

public class SphereParticleOcclusionBlockTest
{
    private static Cuboidf WholeBlock() => new Cuboidf(0f, 0f, 0f, 1f, 1f, 1f);

    [Fact]
    public void A_block_that_fills_its_cell_can_clip_the_smoke_reaching_into_it()
    {
        Assert.True(SphereParticleOcclusion.FillsWholeCell(new[] { WholeBlock() }));
    }

    // A fence or a slab leaves most of its cell open, and clipping the whole cell would cut smoke
    // out of air the player can see straight through.
    [Fact]
    public void A_block_that_only_part_fills_its_cell_never_clips()
    {
        Assert.False(SphereParticleOcclusion.FillsWholeCell(new[] { new Cuboidf(0f, 0f, 0f, 1f, 0.5f, 1f) }));
        Assert.False(SphereParticleOcclusion.FillsWholeCell(new[] { new Cuboidf(0.4f, 0f, 0.4f, 0.6f, 1f, 0.6f) }));
    }

    [Fact]
    public void A_cell_with_no_collision_boxes_at_all_never_clips()
    {
        Assert.False(SphereParticleOcclusion.FillsWholeCell(null));
        Assert.False(SphereParticleOcclusion.FillsWholeCell(new Cuboidf[0]));
    }

    [Fact]
    public void A_full_box_among_partial_ones_still_clips()
    {
        Cuboidf[] boxes = { new Cuboidf(0f, 0f, 0f, 0.5f, 0.5f, 0.5f), WholeBlock() };

        Assert.True(SphereParticleOcclusion.FillsWholeCell(boxes));
    }

    [Fact]
    public void A_point_inside_a_box_is_reported_so_a_puff_that_woke_up_in_terrain_can_be_killed()
    {
        Assert.True(SphereParticleOcclusion.ContainsPoint(new[] { WholeBlock() }, 0.5f, 0.5f, 0.5f));
    }

    [Fact]
    public void A_point_in_the_open_part_of_a_cell_is_left_alone()
    {
        Cuboidf[] slab = { new Cuboidf(0f, 0f, 0f, 1f, 0.5f, 1f) };

        Assert.False(SphereParticleOcclusion.ContainsPoint(slab, 0.5f, 0.9f, 0.5f));
        Assert.True(SphereParticleOcclusion.ContainsPoint(slab, 0.5f, 0.25f, 0.5f));
    }

    [Fact]
    public void A_cell_with_no_boxes_holds_no_points()
    {
        Assert.False(SphereParticleOcclusion.ContainsPoint(null, 0.5f, 0.5f, 0.5f));
        Assert.False(SphereParticleOcclusion.ContainsPoint(new Cuboidf[0], 0.5f, 0.5f, 0.5f));
    }
}

public class SphereParticleOcclusionOffsetTest
{
    [Fact]
    public void An_offset_within_a_block_stays_inside_that_block()
    {
        Assert.InRange(SphereParticleOcclusion.OffsetWithinBlock(12.25), 0f, 1f);
        Assert.InRange(SphereParticleOcclusion.OffsetWithinBlock(-3.75), 0f, 1f);
        Assert.InRange(SphereParticleOcclusion.OffsetWithinBlock(0.0), 0f, 1f);
    }

    // Vintage Story worlds run to hundreds of thousands of blocks from the origin, and the shader
    // rebuilds block boundaries by adding this offset to a position measured from the camera. An
    // offset that carried the world coordinate's magnitude would lose the fraction that matters.
    [Fact]
    public void A_coordinate_far_from_the_world_origin_still_yields_a_usable_offset()
    {
        float offset = SphereParticleOcclusion.OffsetWithinBlock(524288.5);

        Assert.InRange(offset, 0f, 1f);
        Assert.Equal(0.5f, offset, 0.0001f);
    }

    [Fact]
    public void A_negative_coordinate_measures_from_the_block_below_rather_than_going_negative()
    {
        Assert.Equal(0.25f, SphereParticleOcclusion.OffsetWithinBlock(-7.75), 0.0001f);
    }
}

// Reading the cells around a puff costs a block lookup each, and a puff too small to touch any of
// them is clipped by none of them. Puffs are released at a fraction of a block across and grow from
// there, so asking this first is what keeps that cost off the spawn path.
public class SphereParticleOcclusionReachTest
{
    [Fact]
    public void A_puff_smaller_than_its_distance_to_every_face_reaches_no_neighbour()
    {
        Assert.False(SphereParticleOcclusion.ReachesNeighbouringCell(0.1f, 0.5f, 0.5f, 0.5f));
    }

    [Fact]
    public void A_puff_wide_enough_to_cross_a_face_reaches_the_cell_beyond_it()
    {
        Assert.True(SphereParticleOcclusion.ReachesNeighbouringCell(0.6f, 0.5f, 0.5f, 0.5f));
    }

    [Fact]
    public void A_puff_sitting_near_a_face_reaches_across_it_while_still_small()
    {
        Assert.True(SphereParticleOcclusion.ReachesNeighbouringCell(0.1f, 0.02f, 0.5f, 0.5f));
        Assert.True(SphereParticleOcclusion.ReachesNeighbouringCell(0.1f, 0.5f, 0.5f, 0.97f));
    }

    [Fact]
    public void Growing_a_puff_never_takes_away_a_neighbour_it_already_reached()
    {
        bool reachedWhenSmall = SphereParticleOcclusion.ReachesNeighbouringCell(0.3f, 0.5f, 0.5f, 0.5f);

        Assert.True(!reachedWhenSmall
                    || SphereParticleOcclusion.ReachesNeighbouringCell(0.9f, 0.5f, 0.5f, 0.5f));
    }

    [Fact]
    public void A_nonsense_radius_is_treated_as_reaching_so_a_puff_is_never_left_unclipped()
    {
        Assert.True(SphereParticleOcclusion.ReachesNeighbouringCell(float.NaN, 0.5f, 0.5f, 0.5f));
        Assert.True(SphereParticleOcclusion.ReachesNeighbouringCell(float.PositiveInfinity, 0.5f, 0.5f, 0.5f));
    }
}
