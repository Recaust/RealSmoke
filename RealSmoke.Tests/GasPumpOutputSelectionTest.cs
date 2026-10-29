using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

[Collection(RunsAloneCollection.Name)]
public class GasPumpOutputSelectionTest
{
    [Fact]
    public void Every_output_is_directly_selectable_without_reordering_the_list()
    {
        List<BlockPos> outputs = new List<BlockPos>
        {
            new BlockPos(1, 0, 0),
            new BlockPos(2, 0, 0),
            new BlockPos(3, 0, 0)
        };

        for (int outputIndex = 0; outputIndex < outputs.Count; outputIndex++)
        {
            Assert.Same(outputs[outputIndex], BlockEntityBehaviorRealGasPump.SelectOutput(outputs, outputIndex));
        }
    }

    [Theory]
    [InlineData("below", "north", "down")]
    [InlineData("Above", "north", "up")]
    [InlineData("front", "north", "south")]
    [InlineData("back", "north", "north")]
    [InlineData("front", "east", "west")]
    public void A_pump_draws_through_the_face_toward_its_input(string inputLocation, string facing, string intakeFace)
    {
        int intakeFaces = BlockEntityBehaviorRealGasPump.IntakeFaces(inputLocation, BlockFacing.FromCode(facing));

        Assert.Equal(SmokeCellFaces.FaceBit(BlockFacing.FromCode(intakeFace).Index), intakeFaces);
    }

    [Fact]
    public void Left_and_right_are_opposite_sides_beside_the_front()
    {
        int left = BlockEntityBehaviorRealGasPump.IntakeFaces("left", BlockFacing.NORTH);
        int right = BlockEntityBehaviorRealGasPump.IntakeFaces("right", BlockFacing.NORTH);
        int sides = SmokeCellFaces.FaceBit(BlockFacing.indexEAST) | SmokeCellFaces.FaceBit(BlockFacing.indexWEST);

        Assert.NotEqual(left, right);
        Assert.Equal(sides, left | right);
    }

    [Theory]
    [InlineData("within")]
    [InlineData("nonsense")]
    public void A_pump_drawing_from_within_itself_is_reached_through_every_face(string inputLocation)
    {
        Assert.Equal(SmokeCellFaces.AllFaces, BlockEntityBehaviorRealGasPump.IntakeFaces(inputLocation, BlockFacing.NORTH));
    }

    [Fact]
    public void A_pump_with_no_facing_draws_a_sided_input_from_within_itself_rather_than_failing()
    {
        Assert.Equal(SmokeCellFaces.AllFaces, BlockEntityBehaviorRealGasPump.IntakeFaces("front", null));
    }

    [Fact]
    public void Only_a_block_carrying_a_pump_is_recognized_as_one()
    {
        BlockEntityBehaviorType other = new BlockEntityBehaviorType { Name = "Animatable" };

        Assert.False(BlockEntityBehaviorRealGasPump.IsPumpBlock(null));
        Assert.False(BlockEntityBehaviorRealGasPump.IsPumpBlock(new[] { other }));
        Assert.True(BlockEntityBehaviorRealGasPump.IsPumpBlock(new[] { other, PumpBehavior(null) }));
    }

    [Fact]
    public void Recognizing_a_pump_block_allocates_nothing()
    {
        BlockEntityBehaviorType[] behaviors = { PumpBehavior(new JsonObject(new JObject { ["inputLocation"] = "below" })) };
        BlockEntityBehaviorRealGasPump.IsPumpBlock(behaviors);

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        BlockEntityBehaviorRealGasPump.IsPumpBlock(behaviors);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    private static BlockEntityBehaviorType PumpBehavior(JsonObject properties) =>
        new BlockEntityBehaviorType { Name = BlockEntityBehaviorRealGasPump.ClassName, properties = properties };
}
