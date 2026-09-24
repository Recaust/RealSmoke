using System;
using System.Diagnostics;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokePerformanceBaselineAccumulator
{
    private const long MicrosecondsPerSecond = 1000000;

    private readonly long stopwatchFrequency;
    private long sequence;
    private long elapsedStopwatchTicks;
    private int advancedSmokeCount;
    private long interactionStopwatchTicks;
    private long replicationStopwatchTicks;
    private long spatialBucketProbes;
    private long spatialCandidates;
    private long spatialResults;
    private long replicationRecords;
    private long networkBytes;
    private long networkPackets;
    private long environmentCacheHits;
    private long environmentCacheMisses;
    private long maintenancePasses;

    public SmokePerformanceBaselineAccumulator(long stopwatchFrequency)
    {
        if (stopwatchFrequency <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(stopwatchFrequency));
        }

        this.stopwatchFrequency = stopwatchFrequency;
    }

    public void RecordSmokeWork(long startedTimestamp, long completedTimestamp, int smokeAdvancedCount)
    {
        if (startedTimestamp < 0 || completedTimestamp < startedTimestamp || smokeAdvancedCount <= 0)
        {
            return;
        }

        long elapsedTicks = completedTimestamp - startedTimestamp;
        elapsedStopwatchTicks = elapsedTicks > long.MaxValue - elapsedStopwatchTicks
            ? long.MaxValue
            : elapsedStopwatchTicks + elapsedTicks;
        advancedSmokeCount = smokeAdvancedCount > int.MaxValue - advancedSmokeCount
            ? int.MaxValue
            : advancedSmokeCount + smokeAdvancedCount;
    }

    public SmokePerformanceSample TakeSample(int liveSmokeCount)
    {
        sequence++;
        SmokePerformanceSample sample = new SmokePerformanceSample(
            sequence,
            liveSmokeCount,
            advancedSmokeCount,
            ToMicroseconds(elapsedStopwatchTicks),
            motionMicroseconds: 0,
            collisionMicroseconds: 0,
            interactionMicroseconds: ToMicroseconds(interactionStopwatchTicks),
            indexRebuildMicroseconds: 0,
            replicationMicroseconds: ToMicroseconds(replicationStopwatchTicks),
            spatialCandidates,
            acceptedPairs: 0,
            collisionQueries: 0,
            collisionCacheHits: 0,
            deferredInteractions: 0,
            catchUpSteps: 0,
            droppedCatchUpMicroseconds: 0,
            networkBytes,
            networkPackets,
            spatialBucketProbes,
            spatialResults,
            replicationRecords,
            environmentCacheHits,
            environmentCacheMisses,
            maintenancePasses);
        ClearInterval();
        return sample;
    }

    public void RecordSpatialQuery(SmokeSpatialQueryMetrics metrics)
    {
        spatialBucketProbes += metrics.BucketProbes;
        spatialCandidates += metrics.ParcelCandidates;
        spatialResults += metrics.Results;
    }

    public void RecordEnvironmentSamples(long hits, long misses)
    {
        environmentCacheHits += Math.Max(0, hits);
        environmentCacheMisses += Math.Max(0, misses);
    }

    public void RecordMaintenancePass()
    {
        maintenancePasses++;
    }

    public void RecordInteraction(long startedTimestamp, long completedTimestamp)
    {
        RecordDuration(startedTimestamp, completedTimestamp, ref interactionStopwatchTicks);
    }

    public void RecordReplication(
        long startedTimestamp,
        long completedTimestamp,
        long records,
        long bytes,
        long packets)
    {
        RecordDuration(startedTimestamp, completedTimestamp, ref replicationStopwatchTicks);
        replicationRecords += Math.Max(0, records);
        networkBytes += Math.Max(0, bytes);
        networkPackets += Math.Max(0, packets);
    }

    public void Reset()
    {
        sequence = 0;
        ClearInterval();
    }

    private void ClearInterval()
    {
        elapsedStopwatchTicks = 0;
        advancedSmokeCount = 0;
        interactionStopwatchTicks = 0;
        replicationStopwatchTicks = 0;
        spatialBucketProbes = 0;
        spatialCandidates = 0;
        spatialResults = 0;
        replicationRecords = 0;
        networkBytes = 0;
        networkPackets = 0;
        environmentCacheHits = 0;
        environmentCacheMisses = 0;
        maintenancePasses = 0;
    }

    private static void RecordDuration(long startedTimestamp, long completedTimestamp, ref long total)
    {
        if (startedTimestamp >= 0 && completedTimestamp >= startedTimestamp)
        {
            total += completedTimestamp - startedTimestamp;
        }
    }

    private long ToMicroseconds(long stopwatchTicks)
    {
        if (stopwatchTicks <= 0)
        {
            return 0;
        }

        double microseconds = stopwatchTicks * ((double)MicrosecondsPerSecond / stopwatchFrequency);
        return microseconds >= long.MaxValue ? long.MaxValue : (long)microseconds;
    }
}

public sealed class SmokePerformanceBaselineMonitor
{
    public const long NoTimestamp = long.MinValue;

    private readonly SmokePerformanceRecorder recorder;
    private readonly SmokePerformanceBaselineAccumulator accumulator;
    private readonly Func<long> getTimestamp;

    public SmokePerformanceBaselineMonitor(
        SmokePerformanceRecorder recorder,
        SmokePerformanceBaselineAccumulator accumulator,
        Func<long> getTimestamp = null)
    {
        this.recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
        this.accumulator = accumulator ?? throw new ArgumentNullException(nameof(accumulator));
        this.getTimestamp = getTimestamp ?? Stopwatch.GetTimestamp;
    }

    public void Start(string captureName)
    {
        accumulator.Reset();
        recorder.Start(captureName);
    }

    public void CompleteSmokeWork(long startedTimestamp, int smokeAdvancedCount)
    {
        if (startedTimestamp == NoTimestamp || !recorder.IsRecording)
        {
            return;
        }

        accumulator.RecordSmokeWork(startedTimestamp, getTimestamp(), smokeAdvancedCount);
    }

    public long BeginMeasurement()
    {
        return recorder.IsRecording ? getTimestamp() : NoTimestamp;
    }

    public void RecordSpatialQuery(SmokeSpatialQueryMetrics metrics)
    {
        if (recorder.IsRecording) accumulator.RecordSpatialQuery(metrics);
    }

    public void RecordEnvironmentSamples(long hits, long misses)
    {
        if (recorder.IsRecording) accumulator.RecordEnvironmentSamples(hits, misses);
    }

    public void RecordMaintenancePass()
    {
        if (recorder.IsRecording) accumulator.RecordMaintenancePass();
    }

    public void CompleteInteraction(long startedTimestamp)
    {
        if (startedTimestamp != NoTimestamp && recorder.IsRecording)
        {
            accumulator.RecordInteraction(startedTimestamp, getTimestamp());
        }
    }

    public void CompleteReplication(long startedTimestamp, long records, long bytes, long packets)
    {
        if (startedTimestamp != NoTimestamp && recorder.IsRecording)
        {
            accumulator.RecordReplication(startedTimestamp, getTimestamp(), records, bytes, packets);
        }
    }

    public bool TryRecordSample(int liveSmokeCount)
    {
        if (!recorder.IsRecording)
        {
            return false;
        }

        SmokePerformanceSample sample = accumulator.TakeSample(liveSmokeCount);
        return recorder.TryRecord(sample);
    }

    public SmokePerformanceCapture Stop()
    {
        return recorder.Stop();
    }
}

public static class SmokePerformanceInstrumentation
{
    private static SmokePerformanceBaselineMonitor monitor;

    public static void Configure(SmokePerformanceBaselineMonitor performanceMonitor)
    {
        monitor = performanceMonitor ?? throw new ArgumentNullException(nameof(performanceMonitor));
    }

    public static void Clear()
    {
        monitor = null;
    }

    public static void CompleteSmokeWork(long startedTimestamp, int smokeAdvancedCount)
    {
        monitor?.CompleteSmokeWork(startedTimestamp, smokeAdvancedCount);
    }

    public static long BeginMeasurement()
    {
        return monitor?.BeginMeasurement() ?? SmokePerformanceBaselineMonitor.NoTimestamp;
    }

    public static void RecordSpatialQuery(SmokeSpatialQueryMetrics metrics)
    {
        monitor?.RecordSpatialQuery(metrics);
    }

    public static void RecordEnvironmentSamples(long hits, long misses)
    {
        monitor?.RecordEnvironmentSamples(hits, misses);
    }

    public static void RecordMaintenancePass()
    {
        monitor?.RecordMaintenancePass();
    }

    public static void CompleteInteraction(long startedTimestamp)
    {
        monitor?.CompleteInteraction(startedTimestamp);
    }

    public static void CompleteReplication(long startedTimestamp, long records, long bytes, long packets)
    {
        monitor?.CompleteReplication(startedTimestamp, records, bytes, packets);
    }
}
