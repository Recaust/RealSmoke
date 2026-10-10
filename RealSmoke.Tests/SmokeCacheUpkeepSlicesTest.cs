using System;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokeCacheUpkeepSlicesTest
{
    private const int SliceCount = 5;

    [Fact]
    public void A_pass_never_runs_on_an_earlier_slice_than_the_pass_it_depends_on()
    {
        for (int passCount = 1; passCount <= 3 * SliceCount; passCount++)
        {
            int previousSlice = 0;
            for (int pass = 0; pass < passCount; pass++)
            {
                int slice = SmokeCacheUpkeepSlices.SliceOfPass(passCount, pass, SliceCount);
                Assert.InRange(slice, previousSlice, SliceCount - 1);
                previousSlice = slice;
            }
        }
    }

    [Fact]
    public void The_opening_slice_carries_the_first_pass_and_any_overflow()
    {
        Assert.Equal(0, SmokeCacheUpkeepSlices.SliceOfPass(SliceCount + 1, 0, SliceCount));
        Assert.Equal(0, SmokeCacheUpkeepSlices.SliceOfPass(SliceCount + 1, 1, SliceCount));
        Assert.Equal(1, SmokeCacheUpkeepSlices.SliceOfPass(SliceCount + 1, 2, SliceCount));
    }

    [Fact]
    public void The_last_dependent_pass_closes_the_step_once_every_slice_is_used()
    {
        for (int passCount = SliceCount; passCount <= 2 * SliceCount; passCount++)
        {
            Assert.Equal(SliceCount - 1, SmokeCacheUpkeepSlices.SliceOfPass(passCount, passCount - 1, SliceCount));
        }
    }

    [Fact]
    public void Fewer_passes_than_slices_each_take_their_own_slice_and_leave_the_rest_idle()
    {
        Assert.Equal(0, SmokeCacheUpkeepSlices.SliceOfPass(3, 0, SliceCount));
        Assert.Equal(1, SmokeCacheUpkeepSlices.SliceOfPass(3, 1, SliceCount));
        Assert.Equal(2, SmokeCacheUpkeepSlices.SliceOfPass(3, 2, SliceCount));
    }

    [Theory]
    [InlineData(6, -1, SliceCount)]
    [InlineData(6, 0, 0)]
    [InlineData(6, 0, -1)]
    public void Invalid_timing_input_is_rejected_rather_than_silently_mapped(int passCount, int pass, int sliceCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => SmokeCacheUpkeepSlices.SliceOfPass(passCount, pass, sliceCount));
    }
}
