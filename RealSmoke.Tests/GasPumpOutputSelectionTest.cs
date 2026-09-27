using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace RealSmoke.Tests;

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
    [InlineData(null, true)]
    [InlineData("below", true)]
    [InlineData("Below", true)]
    [InlineData("within", false)]
    [InlineData("front", false)]
    public void A_block_draws_from_below_only_through_a_pump_whose_input_is_below(string inputLocation, bool expected)
    {
        JObject properties = inputLocation == null ? new JObject() : new JObject { ["inputLocation"] = inputLocation };
        BlockEntityBehaviorType pump = PumpBehavior(new JsonObject(properties));

        Assert.Equal(expected, BlockEntityBehaviorRealGasPump.DrawsFromBelow(new[] { pump }));
    }

    [Fact]
    public void A_block_without_a_pump_or_its_properties_reads_without_throwing()
    {
        BlockEntityBehaviorType other = new BlockEntityBehaviorType { Name = "Animatable" };

        Assert.False(BlockEntityBehaviorRealGasPump.DrawsFromBelow(null));
        Assert.False(BlockEntityBehaviorRealGasPump.DrawsFromBelow(new[] { other }));
        Assert.True(BlockEntityBehaviorRealGasPump.DrawsFromBelow(new[] { other, PumpBehavior(null) }));
    }

    [Fact]
    public void Checking_whether_a_pump_draws_from_below_allocates_nothing()
    {
        JObject properties = new JObject
        {
            ["inputLocation"] = "below",
            ["outputLocations"] = new JArray("above", "north")
        };
        BlockEntityBehaviorType[] behaviors = { PumpBehavior(new JsonObject(properties)) };
        BlockEntityBehaviorRealGasPump.DrawsFromBelow(behaviors);

        long before = System.GC.GetAllocatedBytesForCurrentThread();
        BlockEntityBehaviorRealGasPump.DrawsFromBelow(behaviors);
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    private static BlockEntityBehaviorType PumpBehavior(JsonObject properties) =>
        new BlockEntityBehaviorType { Name = BlockEntityBehaviorRealGasPump.ClassName, properties = properties };
}
