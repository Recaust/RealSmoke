using RealSmoke.Smoke.Simulation;
using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace RealSmoke.Tests;

public class SmokePerformanceRecorderTest
{
    private const int LargeSampleCapacity = 100000;
    private const int IdleRecorderByteAllowance = 1024;

    [Fact]
    public void An_idle_recorder_reserves_no_sample_buffer()
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        SmokePerformanceRecorder recorder = new SmokePerformanceRecorder(LargeSampleCapacity, LargeSampleCapacity);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.InRange(allocated, 0, IdleRecorderByteAllowance);
        Assert.Equal(LargeSampleCapacity, recorder.SampleCapacity);
        Assert.False(recorder.TryRecord(Sample(1, 100)));
    }

    [Fact]
    public void Recording_is_ignored_until_a_session_starts_and_after_it_stops()
    {
        SmokePerformanceRecorder recorder = new SmokePerformanceRecorder(2, 2);

        Assert.False(recorder.TryRecord(Sample(1, 100)));
        recorder.Start("chimney-3000");
        Assert.True(recorder.TryRecord(Sample(2, 200)));
        SmokePerformanceCapture capture = recorder.Stop();

        Assert.False(recorder.TryRecord(Sample(3, 300)));
        Assert.Equal("chimney-3000", capture.Name);
        SmokePerformanceSample capturedSample = Assert.Single(capture.Samples);
        Assert.Equal(2, capturedSample.Sequence);
    }

    [Fact]
    public void A_full_sample_buffer_preserves_existing_samples_and_marks_the_capture_incomplete()
    {
        SmokePerformanceRecorder recorder = new SmokePerformanceRecorder(2, 2);
        recorder.Start("chimney-3000");

        Assert.True(recorder.TryRecord(Sample(1, 100)));
        Assert.True(recorder.TryRecord(Sample(2, 200)));
        Assert.False(recorder.TryRecord(Sample(3, 300)));
        SmokePerformanceCapture capture = recorder.Stop();

        Assert.True(capture.IsIncomplete);
        Assert.Equal(1, capture.DroppedSampleCount);
        Assert.Equal(new long[] { 1, 2 }, new[] { capture.Samples[0].Sequence, capture.Samples[1].Sequence });
    }

    [Fact]
    public void Markers_are_retained_with_their_sequence_without_resetting_samples()
    {
        SmokePerformanceRecorder recorder = new SmokePerformanceRecorder(2, 2);
        recorder.Start("chimney-3000");
        recorder.TryRecord(Sample(10, 100));

        Assert.True(recorder.TryMark("steady-state", 10));
        recorder.TryRecord(Sample(11, 200));
        SmokePerformanceCapture capture = recorder.Stop();

        Assert.Single(capture.Markers);
        Assert.Equal("steady-state", capture.Markers[0].Name);
        Assert.Equal(10, capture.Markers[0].Sequence);
        Assert.Equal(2, capture.Samples.Length);
    }

    [Fact]
    public void Summary_calculates_percentiles_after_capture_without_mutating_sample_order()
    {
        SmokePerformanceRecorder recorder = new SmokePerformanceRecorder(20, 1);
        recorder.Start("chimney-3000");
        for (int sampleIndex = 20; sampleIndex >= 1; sampleIndex--)
        {
            recorder.TryRecord(Sample(sampleIndex, sampleIndex));
        }

        SmokePerformanceCapture capture = recorder.Stop();
        SmokePerformanceTimingSummary summary = SmokePerformanceSummary.ForSimulation(capture);

        Assert.Equal(10.5, summary.AverageMicroseconds);
        Assert.Equal(10, summary.P50Microseconds);
        Assert.Equal(19, summary.P95Microseconds);
        Assert.Equal(20, summary.P99Microseconds);
        Assert.Equal(20, summary.MaximumMicroseconds);
        Assert.Equal(20, capture.Samples[0].SimulationMicroseconds);
    }

    [Fact]
    public void Writer_creates_a_unique_complete_capture_with_stable_capacity_metadata()
    {
        string resultRoot = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        SmokePerformanceRecorder recorder = new SmokePerformanceRecorder(2, 1);
        recorder.Start("baseline-3000");
        recorder.TryRecord(Sample(1, 100));
        SmokePerformanceCapture capture = recorder.Stop();
        SmokePerformanceSessionMetadata metadata = new SmokePerformanceSessionMetadata(
            "chimney",
            smokeCount: 3000,
            gameVersion: "1.22.x",
            modVersion: "0.0.0-test",
            gitCommit: "abc123");

        try
        {
            string captureDirectory = new SmokePerformanceCaptureWriter().Write(resultRoot, capture, metadata);
            JObject summary = JObject.Parse(File.ReadAllText(Path.Combine(captureDirectory, "summary.json")));

            Assert.True(File.Exists(Path.Combine(captureDirectory, "samples.csv")));
            Assert.True(File.Exists(Path.Combine(captureDirectory, "metadata.json")));
            Assert.Equal("baseline-3000", (string)summary["name"]);
            Assert.True((bool)summary["complete"]);
            Assert.Equal(1, (int)summary["sampleCount"]);
            Assert.Equal(2, (int)summary["sampleCapacity"]);
            Assert.Equal(1, (int)summary["markerCapacity"]);
            Assert.Equal(0, (int)summary["overflowedSampleCount"]);
            Assert.Equal("chimney", (string)summary["metadata"]["scenario"]);
            JToken sampleCadence = summary["metadata"]["sampleCadenceMilliseconds"];
            Assert.NotNull(sampleCadence);
            Assert.Equal(JTokenType.Null, sampleCadence.Type);
            Assert.Contains("sequence,liveSmokeCount", File.ReadAllText(Path.Combine(captureDirectory, "samples.csv")));

            string secondCaptureDirectory = new SmokePerformanceCaptureWriter().Write(resultRoot, capture, metadata);
            Assert.NotEqual(captureDirectory, secondCaptureDirectory);
            Assert.EndsWith("-2", secondCaptureDirectory);
            Assert.True(File.Exists(Path.Combine(secondCaptureDirectory, "summary.json")));
        }
        finally
        {
            if (Directory.Exists(resultRoot))
            {
                Directory.Delete(resultRoot, recursive: true);
            }
        }
    }

    private static SmokePerformanceSample Sample(long sequence, long simulationMicroseconds)
    {
        return new SmokePerformanceSample(
            sequence,
            liveSmokeCount: 3000,
            advancedSmokeCount: 3000,
            simulationMicroseconds,
            motionMicroseconds: 0,
            collisionMicroseconds: 0,
            interactionMicroseconds: 0,
            indexRebuildMicroseconds: 0,
            replicationMicroseconds: 0,
            spatialCandidates: 0,
            acceptedPairs: 0,
            collisionQueries: 0,
            collisionCacheHits: 0,
            deferredInteractions: 0,
            catchUpSteps: 0,
            droppedCatchUpMicroseconds: 0,
            networkBytes: 0,
            networkPackets: 0);
    }
}
