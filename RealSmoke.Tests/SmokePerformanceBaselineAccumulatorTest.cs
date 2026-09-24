using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

public class SmokePerformanceBaselineAccumulatorTest
{
    private const long StopwatchFrequency = 1000000;

    [Fact]
    public void A_sample_aggregates_entity_tick_time_and_advanced_count_then_resets()
    {
        SmokePerformanceBaselineAccumulator accumulator = new SmokePerformanceBaselineAccumulator(StopwatchFrequency);

        accumulator.RecordSmokeWork(100, 500, 1);
        accumulator.RecordSmokeWork(700, 1300, 1);
        SmokePerformanceSample firstSample = accumulator.TakeSample(liveSmokeCount: 3);
        SmokePerformanceSample secondSample = accumulator.TakeSample(liveSmokeCount: 1);

        Assert.Equal(1, firstSample.Sequence);
        Assert.Equal(3, firstSample.LiveSmokeCount);
        Assert.Equal(2, firstSample.AdvancedSmokeCount);
        Assert.Equal(1000, firstSample.SimulationMicroseconds);
        Assert.Equal(2, secondSample.Sequence);
        Assert.Equal(1, secondSample.LiveSmokeCount);
        Assert.Equal(0, secondSample.AdvancedSmokeCount);
        Assert.Equal(0, secondSample.SimulationMicroseconds);
    }

    [Fact]
    public void An_invalid_or_backwards_timestamp_does_not_corrupt_the_next_sample()
    {
        SmokePerformanceBaselineAccumulator accumulator = new SmokePerformanceBaselineAccumulator(StopwatchFrequency);

        accumulator.RecordSmokeWork(500, 400, 1);
        accumulator.RecordSmokeWork(100, 200, 1);
        SmokePerformanceSample sample = accumulator.TakeSample(liveSmokeCount: 1);

        Assert.Equal(1, sample.AdvancedSmokeCount);
        Assert.Equal(100, sample.SimulationMicroseconds);
    }

    [Fact]
    public void A_controller_step_records_all_smoke_advanced_in_one_timed_interval()
    {
        SmokePerformanceBaselineAccumulator accumulator = new SmokePerformanceBaselineAccumulator(StopwatchFrequency);

        accumulator.RecordSmokeWork(100, 600, 3);
        SmokePerformanceSample sample = accumulator.TakeSample(liveSmokeCount: 3);

        Assert.Equal(3, sample.AdvancedSmokeCount);
        Assert.Equal(500, sample.SimulationMicroseconds);
    }

    [Fact]
    public void Reset_discards_a_partial_measurement_and_restarts_sequence_numbering()
    {
        SmokePerformanceBaselineAccumulator accumulator = new SmokePerformanceBaselineAccumulator(StopwatchFrequency);
        accumulator.RecordSmokeWork(0, 100, 1);
        accumulator.TakeSample(liveSmokeCount: 1);

        accumulator.RecordSmokeWork(0, 100, 1);
        accumulator.Reset();
        SmokePerformanceSample sample = accumulator.TakeSample(liveSmokeCount: 1);

        Assert.Equal(1, sample.Sequence);
        Assert.Equal(0, sample.AdvancedSmokeCount);
        Assert.Equal(0, sample.SimulationMicroseconds);
    }

    [Fact]
    public void An_unrepresentably_large_accumulated_duration_saturates_instead_of_wrapping_negative()
    {
        SmokePerformanceBaselineAccumulator accumulator = new SmokePerformanceBaselineAccumulator(StopwatchFrequency);

        accumulator.RecordSmokeWork(0, long.MaxValue, 1);
        accumulator.RecordSmokeWork(0, long.MaxValue, 1);
        SmokePerformanceSample sample = accumulator.TakeSample(liveSmokeCount: 1);

        Assert.Equal(long.MaxValue, sample.SimulationMicroseconds);
    }

    [Fact]
    public void Phase_and_volume_counters_are_aggregated_then_reset()
    {
        SmokePerformanceBaselineAccumulator accumulator = new SmokePerformanceBaselineAccumulator(StopwatchFrequency);

        accumulator.RecordSpatialQuery(new SmokeSpatialQueryMetrics(4, 3, 2));
        accumulator.RecordEnvironmentSamples(hits: 6, misses: 2);
        accumulator.RecordMaintenancePass();
        accumulator.RecordInteraction(100, 140);
        accumulator.RecordReplication(200, 260, records: 7, bytes: 80, packets: 2);
        SmokePerformanceSample measured = accumulator.TakeSample(liveSmokeCount: 5);
        SmokePerformanceSample reset = accumulator.TakeSample(liveSmokeCount: 5);

        Assert.Equal(4, measured.SpatialBucketProbes);
        Assert.Equal(3, measured.SpatialCandidates);
        Assert.Equal(2, measured.SpatialResults);
        Assert.Equal(6, measured.EnvironmentCacheHits);
        Assert.Equal(2, measured.EnvironmentCacheMisses);
        Assert.Equal(2, measured.EnvironmentEngineSamples);
        Assert.Equal(1, measured.MaintenancePasses);
        Assert.Equal(40, measured.InteractionMicroseconds);
        Assert.Equal(60, measured.ReplicationMicroseconds);
        Assert.Equal(7, measured.ReplicationRecords);
        Assert.Equal(80, measured.NetworkBytes);
        Assert.Equal(2, measured.NetworkPackets);
        Assert.Equal(0, reset.SpatialBucketProbes);
        Assert.Equal(0, reset.EnvironmentEngineSamples);
        Assert.Equal(0, reset.MaintenancePasses);
        Assert.Equal(0, reset.ReplicationRecords);
    }
}

public class SmokePerformanceBaselineMonitorTest
{
    [Fact]
    public void Monitor_records_entity_ticks_only_while_the_capture_is_running()
    {
        long timestamp = 100;
        SmokePerformanceRecorder recorder = new SmokePerformanceRecorder(2, 1);
        SmokePerformanceBaselineAccumulator accumulator = new SmokePerformanceBaselineAccumulator(1000000);
        SmokePerformanceBaselineMonitor monitor = new SmokePerformanceBaselineMonitor(recorder, accumulator, () => timestamp);

        Assert.Equal(long.MinValue, monitor.BeginMeasurement());
        monitor.Start("baseline-3000");
        long startedTimestamp = monitor.BeginMeasurement();
        timestamp = 350;
        monitor.CompleteSmokeWork(startedTimestamp, 1);
        Assert.True(monitor.TryRecordSample(liveSmokeCount: 3));
        SmokePerformanceCapture capture = monitor.Stop();

        SmokePerformanceSample sample = Assert.Single(capture.Samples);
        Assert.Equal(1, sample.AdvancedSmokeCount);
        Assert.Equal(250, sample.SimulationMicroseconds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_interval_counter_starts_from_zero_after_a_sample_or_a_reset(bool resetInsteadOfSampling)
    {
        SmokePerformanceBaselineAccumulator accumulator = new SmokePerformanceBaselineAccumulator(1000);
        accumulator.RecordSmokeWork(0, 100, 3);
        accumulator.RecordInteraction(0, 100);
        accumulator.RecordReplication(0, 100, 4, 5, 6);
        accumulator.RecordSpatialQuery(new SmokeSpatialQueryMetrics(7, 8, 9));
        accumulator.RecordEnvironmentSamples(10, 11);
        accumulator.RecordMaintenancePass();
        if (resetInsteadOfSampling) accumulator.Reset();
        else accumulator.TakeSample(0);

        SmokePerformanceSample sample = accumulator.TakeSample(0);

        Assert.Equal(0, sample.AdvancedSmokeCount);
        Assert.Equal(0, sample.SimulationMicroseconds);
        Assert.Equal(0, sample.InteractionMicroseconds);
        Assert.Equal(0, sample.ReplicationMicroseconds);
        Assert.Equal(0, sample.ReplicationRecords);
        Assert.Equal(0, sample.NetworkBytes);
        Assert.Equal(0, sample.NetworkPackets);
        Assert.Equal(0, sample.SpatialBucketProbes);
        Assert.Equal(0, sample.SpatialCandidates);
        Assert.Equal(0, sample.SpatialResults);
        Assert.Equal(0, sample.EnvironmentCacheHits);
        Assert.Equal(0, sample.EnvironmentCacheMisses);
        Assert.Equal(0, sample.MaintenancePasses);
        Assert.Equal(resetInsteadOfSampling ? 1 : 2, sample.Sequence);
    }
}
