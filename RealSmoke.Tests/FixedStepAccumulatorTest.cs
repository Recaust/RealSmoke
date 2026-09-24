using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class FixedStepAccumulatorTest
{
    private const double PhysicsStepSeconds = 0.1;
    private const int MaximumCatchUpSteps = 5;
    private const double Tolerance = 0.000001;

    [Fact]
    public void Partial_elapsed_time_is_held_until_a_complete_fixed_step_is_due()
    {
        FixedStepAccumulator accumulator = new FixedStepAccumulator(PhysicsStepSeconds, MaximumCatchUpSteps);
        int stepCount = accumulator.Advance(0.25, _ => { });

        Assert.Equal(2, stepCount);
        Assert.Equal(0.05, accumulator.PendingSeconds, Tolerance);
    }

    [Fact]
    public void A_stall_runs_only_the_catch_up_cap_and_records_discarded_time()
    {
        FixedStepAccumulator accumulator = new FixedStepAccumulator(PhysicsStepSeconds, MaximumCatchUpSteps);
        int processedSteps = 0;

        int stepCount = accumulator.Advance(0.7, _ => processedSteps++);

        Assert.Equal(MaximumCatchUpSteps, stepCount);
        Assert.Equal(MaximumCatchUpSteps, processedSteps);
        Assert.Equal(0, accumulator.PendingSeconds, Tolerance);
        Assert.Equal(0.2, accumulator.DroppedSeconds, Tolerance);
    }

    [Fact]
    public void An_invalid_elapsed_time_is_ignored_without_corrupting_the_accumulator()
    {
        FixedStepAccumulator accumulator = new FixedStepAccumulator(PhysicsStepSeconds, MaximumCatchUpSteps);

        accumulator.Advance(double.NaN, _ => { });
        accumulator.Advance(-1, _ => { });

        Assert.Equal(0, accumulator.PendingSeconds, Tolerance);
        Assert.Equal(0, accumulator.DroppedSeconds, Tolerance);
    }
}
