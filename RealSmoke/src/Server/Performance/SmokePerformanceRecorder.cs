using System;

namespace RealSmoke.Smoke.Simulation;

public readonly struct SmokePerformanceSample
{
    public SmokePerformanceSample(
        long sequence,
        int liveSmokeCount,
        int advancedSmokeCount,
        long simulationMicroseconds,
        long motionMicroseconds,
        long collisionMicroseconds,
        long interactionMicroseconds,
        long indexRebuildMicroseconds,
        long replicationMicroseconds,
        long spatialCandidates,
        long acceptedPairs,
        long collisionQueries,
        long collisionCacheHits,
        long deferredInteractions,
        int catchUpSteps,
        long droppedCatchUpMicroseconds,
        long networkBytes,
        long networkPackets,
        long spatialBucketProbes = 0,
        long spatialResults = 0,
        long replicationRecords = 0,
        long environmentCacheHits = 0,
        long environmentCacheMisses = 0,
        long maintenancePasses = 0)
    {
        Sequence = sequence;
        LiveSmokeCount = liveSmokeCount;
        AdvancedSmokeCount = advancedSmokeCount;
        SimulationMicroseconds = simulationMicroseconds;
        MotionMicroseconds = motionMicroseconds;
        CollisionMicroseconds = collisionMicroseconds;
        InteractionMicroseconds = interactionMicroseconds;
        IndexRebuildMicroseconds = indexRebuildMicroseconds;
        ReplicationMicroseconds = replicationMicroseconds;
        SpatialCandidates = spatialCandidates;
        AcceptedPairs = acceptedPairs;
        CollisionQueries = collisionQueries;
        CollisionCacheHits = collisionCacheHits;
        DeferredInteractions = deferredInteractions;
        CatchUpSteps = catchUpSteps;
        DroppedCatchUpMicroseconds = droppedCatchUpMicroseconds;
        NetworkBytes = networkBytes;
        NetworkPackets = networkPackets;
        SpatialBucketProbes = spatialBucketProbes;
        SpatialResults = spatialResults;
        ReplicationRecords = replicationRecords;
        EnvironmentCacheHits = environmentCacheHits;
        EnvironmentCacheMisses = environmentCacheMisses;
        MaintenancePasses = maintenancePasses;
    }

    public long Sequence { get; }
    public int LiveSmokeCount { get; }
    public int AdvancedSmokeCount { get; }
    public long SimulationMicroseconds { get; }
    public long MotionMicroseconds { get; }
    public long CollisionMicroseconds { get; }
    public long InteractionMicroseconds { get; }
    public long IndexRebuildMicroseconds { get; }
    public long ReplicationMicroseconds { get; }
    public long SpatialCandidates { get; }
    public long AcceptedPairs { get; }
    public long CollisionQueries { get; }
    public long CollisionCacheHits { get; }
    public long DeferredInteractions { get; }
    public int CatchUpSteps { get; }
    public long DroppedCatchUpMicroseconds { get; }
    public long NetworkBytes { get; }
    public long NetworkPackets { get; }
    public long SpatialBucketProbes { get; }
    public long SpatialResults { get; }
    public long ReplicationRecords { get; }
    public long EnvironmentCacheHits { get; }
    public long EnvironmentCacheMisses { get; }
    public long EnvironmentEngineSamples => EnvironmentCacheMisses;
    public long MaintenancePasses { get; }
}

public readonly struct SmokePerformanceMarker
{
    public SmokePerformanceMarker(string name, long sequence)
    {
        Name = name;
        Sequence = sequence;
    }

    public string Name { get; }
    public long Sequence { get; }
}

public sealed class SmokePerformanceCapture
{
    public SmokePerformanceCapture(
        string name,
        SmokePerformanceSample[] samples,
        SmokePerformanceMarker[] markers,
        int sampleCapacity,
        int markerCapacity,
        int droppedSampleCount,
        int droppedMarkerCount,
        DateTimeOffset startedAtUtc,
        DateTimeOffset stoppedAtUtc)
    {
        Name = name;
        Samples = samples;
        Markers = markers;
        SampleCapacity = sampleCapacity;
        MarkerCapacity = markerCapacity;
        DroppedSampleCount = droppedSampleCount;
        DroppedMarkerCount = droppedMarkerCount;
        StartedAtUtc = startedAtUtc;
        StoppedAtUtc = stoppedAtUtc;
    }

    public string Name { get; }
    public SmokePerformanceSample[] Samples { get; }
    public SmokePerformanceMarker[] Markers { get; }
    public int SampleCapacity { get; }
    public int MarkerCapacity { get; }
    public int DroppedSampleCount { get; }
    public int DroppedMarkerCount { get; }
    public DateTimeOffset StartedAtUtc { get; }
    public DateTimeOffset StoppedAtUtc { get; }
    public bool IsIncomplete => Samples.Length == 0 || DroppedSampleCount > 0 || DroppedMarkerCount > 0;
}

public sealed class SmokePerformanceRecorder
{
    public SmokePerformanceRecorder(int sampleCapacity, int markerCapacity)
    {
        if (sampleCapacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleCapacity));
        }

        if (markerCapacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(markerCapacity));
        }

        SampleCapacity = sampleCapacity;
        MarkerCapacity = markerCapacity;
    }

    private SmokePerformanceSample[] samples;
    private SmokePerformanceMarker[] markers;
    private string name;
    private int sampleCount;
    private int markerCount;
    private int droppedSampleCount;
    private int droppedMarkerCount;
    private DateTimeOffset startedAtUtc;

    public bool IsRecording { get; private set; }
    public int SampleCapacity { get; }
    public int MarkerCapacity { get; }
    public int SampleCount => sampleCount;

    public void Start(string sessionName)
    {
        if (string.IsNullOrWhiteSpace(sessionName))
        {
            throw new ArgumentException("A benchmark session name is required.", nameof(sessionName));
        }

        samples ??= new SmokePerformanceSample[SampleCapacity];
        markers ??= new SmokePerformanceMarker[MarkerCapacity];
        name = sessionName;
        sampleCount = 0;
        markerCount = 0;
        droppedSampleCount = 0;
        droppedMarkerCount = 0;
        startedAtUtc = DateTimeOffset.UtcNow;
        IsRecording = true;
    }

    public bool TryRecord(in SmokePerformanceSample sample)
    {
        if (!IsRecording)
        {
            return false;
        }

        if (sampleCount == samples.Length)
        {
            droppedSampleCount++;
            return false;
        }

        samples[sampleCount] = sample;
        sampleCount++;
        return true;
    }

    public bool TryMark(string markerName, long sequence)
    {
        if (!IsRecording)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(markerName))
        {
            throw new ArgumentException("A benchmark marker name is required.", nameof(markerName));
        }

        if (markerCount == markers.Length)
        {
            droppedMarkerCount++;
            return false;
        }

        markers[markerCount] = new SmokePerformanceMarker(markerName, sequence);
        markerCount++;
        return true;
    }

    public SmokePerformanceCapture Stop()
    {
        if (!IsRecording)
        {
            throw new InvalidOperationException("No benchmark session is running.");
        }

        IsRecording = false;
        return new SmokePerformanceCapture(
            name,
            CopyUsedSamples(),
            CopyUsedMarkers(),
            SampleCapacity,
            MarkerCapacity,
            droppedSampleCount,
            droppedMarkerCount,
            startedAtUtc,
            DateTimeOffset.UtcNow);
    }

    private SmokePerformanceSample[] CopyUsedSamples()
    {
        SmokePerformanceSample[] capturedSamples = new SmokePerformanceSample[sampleCount];
        Array.Copy(samples, capturedSamples, sampleCount);
        return capturedSamples;
    }

    private SmokePerformanceMarker[] CopyUsedMarkers()
    {
        SmokePerformanceMarker[] capturedMarkers = new SmokePerformanceMarker[markerCount];
        Array.Copy(markers, capturedMarkers, markerCount);
        return capturedMarkers;
    }
}

public readonly struct SmokePerformanceTimingSummary
{
    public SmokePerformanceTimingSummary(
        double averageMicroseconds,
        long p50Microseconds,
        long p95Microseconds,
        long p99Microseconds,
        long maximumMicroseconds)
    {
        AverageMicroseconds = averageMicroseconds;
        P50Microseconds = p50Microseconds;
        P95Microseconds = p95Microseconds;
        P99Microseconds = p99Microseconds;
        MaximumMicroseconds = maximumMicroseconds;
    }

    public double AverageMicroseconds { get; }
    public long P50Microseconds { get; }
    public long P95Microseconds { get; }
    public long P99Microseconds { get; }
    public long MaximumMicroseconds { get; }
}

public static class SmokePerformanceSummary
{
    private const double MedianPercentile = 0.50;
    private const double P95Percentile = 0.95;
    private const double P99Percentile = 0.99;

    public static SmokePerformanceTimingSummary ForSimulation(SmokePerformanceCapture capture)
    {
        if (capture == null)
        {
            throw new ArgumentNullException(nameof(capture));
        }

        if (capture.Samples.Length == 0)
        {
            throw new ArgumentException("A performance capture needs at least one sample.", nameof(capture));
        }

        long[] sortedMicroseconds = new long[capture.Samples.Length];
        long totalMicroseconds = 0;
        for (int sampleIndex = 0; sampleIndex < capture.Samples.Length; sampleIndex++)
        {
            long simulationMicroseconds = capture.Samples[sampleIndex].SimulationMicroseconds;
            sortedMicroseconds[sampleIndex] = simulationMicroseconds;
            totalMicroseconds += simulationMicroseconds;
        }

        Array.Sort(sortedMicroseconds);
        return new SmokePerformanceTimingSummary(
            (double)totalMicroseconds / sortedMicroseconds.Length,
            NearestRank(sortedMicroseconds, MedianPercentile),
            NearestRank(sortedMicroseconds, P95Percentile),
            NearestRank(sortedMicroseconds, P99Percentile),
            sortedMicroseconds[sortedMicroseconds.Length - 1]);
    }

    private static long NearestRank(long[] sortedValues, double percentile)
    {
        int rank = (int)Math.Ceiling(percentile * sortedValues.Length);
        return sortedValues[rank - 1];
    }
}
