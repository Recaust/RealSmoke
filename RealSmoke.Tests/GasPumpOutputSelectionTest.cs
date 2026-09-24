using System.Collections.Generic;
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
}
