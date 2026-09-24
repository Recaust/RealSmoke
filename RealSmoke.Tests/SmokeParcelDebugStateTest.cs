using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeParcelDebugStateTest
{
    [Fact]
    public void Disabled_debug_batch_clears_authoritative_markers()
    {
        SmokeParcelDebugState state = new SmokeParcelDebugState();
        state.Apply(new SmokeParcelDebugBatch
        {
            Enabled = true,
            Records = new List<SmokeParcelDebugRecord> { new SmokeParcelDebugRecord { PositionX = 1 } }
        });

        state.Apply(new SmokeParcelDebugBatch { Enabled = false });

        Assert.False(state.Enabled);
        Assert.Empty(state.Records);
    }
}
