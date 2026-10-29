using System;
using RealSmoke;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

public class FacingTowardSourceTest
{
    private static readonly BlockPos Source = new BlockPos(10, 20, 30, 0);

    [Fact]
    public void The_block_east_of_the_source_is_entered_through_its_west_side()
    {
        BlockPos east = new BlockPos(11, 20, 30, 0);

        Assert.Equal(BlockFacing.WEST, GasUtils.FacingTowardSource(Source, east));
    }

    [Fact]
    public void The_block_west_of_the_source_is_entered_through_its_east_side()
    {
        BlockPos west = new BlockPos(9, 20, 30, 0);

        Assert.Equal(BlockFacing.EAST, GasUtils.FacingTowardSource(Source, west));
    }

    [Fact]
    public void The_block_north_of_the_source_is_entered_through_its_south_side()
    {
        BlockPos north = new BlockPos(10, 20, 29, 0);

        Assert.Equal(BlockFacing.SOUTH, GasUtils.FacingTowardSource(Source, north));
    }

    [Fact]
    public void The_block_south_of_the_source_is_entered_through_its_north_side()
    {
        BlockPos south = new BlockPos(10, 20, 31, 0);

        Assert.Equal(BlockFacing.NORTH, GasUtils.FacingTowardSource(Source, south));
    }

    [Fact]
    public void The_block_below_the_source_is_entered_through_its_top()
    {
        BlockPos below = new BlockPos(10, 19, 30, 0);

        Assert.Equal(BlockFacing.UP, GasUtils.FacingTowardSource(Source, below));
    }

    [Fact]
    public void The_block_above_the_source_is_entered_through_its_underside()
    {
        BlockPos above = new BlockPos(10, 21, 30, 0);

        Assert.Equal(BlockFacing.DOWN, GasUtils.FacingTowardSource(Source, above));
    }

    [Fact]
    public void A_block_offset_on_several_axes_picks_one_side_rather_than_failing()
    {
        BlockPos diagonal = new BlockPos(11, 21, 31, 0);

        Assert.Equal(BlockFacing.WEST, GasUtils.FacingTowardSource(Source, diagonal));
    }

    [Fact]
    public void A_block_at_the_source_position_still_yields_a_side()
    {
        Assert.NotNull(GasUtils.FacingTowardSource(Source, new BlockPos(10, 20, 30, 0)));
    }
}

[Collection(RunsAloneCollection.Name)]
public class DragTest
{
    private const double Tolerance = 0.0001;

    [Fact]
    public void Drag_slows_the_gas_down()
    {
        Vec3d motion = new Vec3d(0.4, 0, 0);

        ApplyDrag(ref motion, dragCoefficient: 0.5, deltaTime: 0.1);

        Assert.InRange(motion.X, 0, 0.4);
    }

    [Fact]
    public void Drag_does_not_turn_the_gas_around_however_long_the_tick_ran()
    {
        Vec3d motion = new Vec3d(0.4, -0.2, 0.1);

        ApplyDrag(ref motion, dragCoefficient: 0.9, deltaTime: 1000);

        Assert.True(motion.X >= 0, "drag reversed the X direction");
        Assert.True(motion.Y <= 0, "drag reversed the Y direction");
        Assert.True(motion.Z >= 0, "drag reversed the Z direction");
    }

    [Fact]
    public void Drag_never_pushes_the_gas_past_a_standstill()
    {
        Vec3d motion = new Vec3d(0.4, 0, 0);

        ApplyDrag(ref motion, dragCoefficient: 1, deltaTime: 1000);

        Assert.Equal(0, motion.Length(), Tolerance);
    }

    [Fact]
    public void Drag_keeps_the_gas_traveling_the_way_it_was_pointed()
    {
        Vec3d motion = new Vec3d(0.3, 0.4, 0);

        ApplyDrag(ref motion, dragCoefficient: 0.5, deltaTime: 0.1);

        Assert.Equal(0.3 / 0.4, motion.X / motion.Y, Tolerance);
    }

    [Fact]
    public void Gas_at_a_standstill_is_left_alone_rather_than_divided_by_zero()
    {
        Vec3d motion = new Vec3d(0, 0, 0);

        ApplyDrag(ref motion, dragCoefficient: 0.5, deltaTime: 0.1);

        Assert.False(double.IsNaN(motion.X) || double.IsNaN(motion.Y) || double.IsNaN(motion.Z));
        Assert.Equal(0, motion.Length(), Tolerance);
    }

    [Fact]
    public void Gas_that_is_not_dragged_at_all_keeps_its_speed()
    {
        Vec3d motion = new Vec3d(0.4, 0, 0);

        ApplyDrag(ref motion, dragCoefficient: 0, deltaTime: 0.1);

        Assert.Equal(0.4, motion.X, Tolerance);
    }

    [Fact]
    public void The_component_overload_allocates_no_garbage()
    {
        double x = 0.4;
        double y = 0;
        double z = 0;
        GasUtils.ApplyDrag(ref x, ref y, ref z, dragCoefficient: 0.5, deltaTime: 0.1);

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        GasUtils.ApplyDrag(ref x, ref y, ref z, dragCoefficient: 0.5, deltaTime: 0.1);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.Equal(0, allocated);
    }

    [Theory]
    [InlineData("east", "north", "east")]
    [InlineData(null, "north", "north")]
    [InlineData(null, "s", "south")]
    public void Facing_prefers_the_side_variant_and_falls_back_to_the_orientation_initial(
        string side, string orientation, string expected)
    {
        Assert.Equal(expected, GasUtils.FacingFromVariants(side, orientation)?.Code);
    }

    [Fact]
    public void A_block_with_neither_variant_has_no_facing()
    {
        Assert.Null(GasUtils.FacingFromVariants(null, null));
    }

    private static void ApplyDrag(ref Vec3d motion, double dragCoefficient, double deltaTime)
    {
        double x = motion.X;
        double y = motion.Y;
        double z = motion.Z;
        GasUtils.ApplyDrag(ref x, ref y, ref z, dragCoefficient, deltaTime);
        motion = new Vec3d(x, y, z);
    }
}
