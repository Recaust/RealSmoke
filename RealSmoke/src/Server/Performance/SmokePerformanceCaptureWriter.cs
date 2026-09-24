using System;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokePerformanceSessionMetadata
{
    public SmokePerformanceSessionMetadata(
        string scenarioName,
        int smokeCount,
        string gameVersion,
        string modVersion,
        string gitCommit,
        int? sampleCadenceMilliseconds = null)
    {
        ScenarioName = scenarioName;
        SmokeCount = smokeCount;
        GameVersion = gameVersion;
        ModVersion = modVersion;
        GitCommit = gitCommit;
        SampleCadenceMilliseconds = sampleCadenceMilliseconds;
    }

    public string ScenarioName { get; }
    public int SmokeCount { get; }
    public string GameVersion { get; }
    public string ModVersion { get; }
    public string GitCommit { get; }
    public int? SampleCadenceMilliseconds { get; }
}

public sealed class SmokePerformanceCaptureWriter
{
    private const int SchemaVersion = 1;
    private const int FirstDuplicateSuffix = 2;
    private const string CaptureDirectoryTimestampFormat = "yyyy-MM-ddTHH-mm-ss";
    private const string MetadataFileName = "metadata.json";
    private const string SamplesFileName = "samples.csv";
    private const string SummaryFileName = "summary.json";

    public string Write(
        string resultRoot,
        SmokePerformanceCapture capture,
        SmokePerformanceSessionMetadata metadata)
    {
        if (string.IsNullOrWhiteSpace(resultRoot))
        {
            throw new ArgumentException("A result directory is required.", nameof(resultRoot));
        }

        if (capture == null)
        {
            throw new ArgumentNullException(nameof(capture));
        }

        if (metadata == null)
        {
            throw new ArgumentNullException(nameof(metadata));
        }

        Directory.CreateDirectory(resultRoot);
        string captureDirectoryName = BuildCaptureDirectoryName(capture);
        int duplicateSuffix = FirstDuplicateSuffix;
        while (true)
        {
            string captureDirectory = BuildUniqueCaptureDirectory(resultRoot, captureDirectoryName, duplicateSuffix);
            string stagingDirectory = Path.Combine(resultRoot, $".{Path.GetFileName(captureDirectory)}-{Guid.NewGuid():N}.tmp");
            Directory.CreateDirectory(stagingDirectory);

            try
            {
                File.WriteAllText(Path.Combine(stagingDirectory, MetadataFileName), BuildMetadataJson(metadata));
                File.WriteAllText(Path.Combine(stagingDirectory, SamplesFileName), BuildSamplesCsv(capture));
                File.WriteAllText(Path.Combine(stagingDirectory, SummaryFileName), BuildSummaryJson(capture, metadata));
                Directory.Move(stagingDirectory, captureDirectory);
                return captureDirectory;
            }
            catch (IOException) when (Directory.Exists(captureDirectory))
            {
                Directory.Delete(stagingDirectory, recursive: true);
                duplicateSuffix++;
            }
            catch
            {
                Directory.Delete(stagingDirectory, recursive: true);
                throw;
            }
        }
    }

    private static string BuildCaptureDirectoryName(SmokePerformanceCapture capture)
    {
        return $"{capture.StartedAtUtc.ToString(CaptureDirectoryTimestampFormat, CultureInfo.InvariantCulture)}_{SanitizeDirectoryComponent(capture.Name)}";
    }

    private static string BuildUniqueCaptureDirectory(string resultRoot, string captureDirectoryName, int duplicateSuffix)
    {
        string suffix = duplicateSuffix == FirstDuplicateSuffix ? string.Empty : $"-{duplicateSuffix}";
        string candidate = Path.Combine(resultRoot, captureDirectoryName + suffix);
        if (!Directory.Exists(candidate))
        {
            return candidate;
        }

        return Path.Combine(resultRoot, captureDirectoryName + $"-{duplicateSuffix}");
    }

    private static string SanitizeDirectoryComponent(string value)
    {
        StringBuilder sanitized = new StringBuilder(value.Length);
        char[] invalidCharacters = Path.GetInvalidFileNameChars();
        for (int characterIndex = 0; characterIndex < value.Length; characterIndex++)
        {
            char character = value[characterIndex];
            sanitized.Append(Array.IndexOf(invalidCharacters, character) >= 0 || char.IsWhiteSpace(character) ? '-' : character);
        }

        string sanitizedValue = sanitized.ToString().Trim('.');
        if (sanitizedValue.Length == 0)
        {
            throw new ArgumentException("The benchmark session name has no valid directory characters.", nameof(value));
        }

        return sanitizedValue;
    }

    private static string BuildSamplesCsv(SmokePerformanceCapture capture)
    {
        StringBuilder csv = new StringBuilder();
        csv.AppendLine("sequence,liveSmokeCount,advancedSmokeCount,simulationMicroseconds,motionMicroseconds,collisionMicroseconds,interactionMicroseconds,indexRebuildMicroseconds,replicationMicroseconds,spatialBucketProbes,spatialCandidates,spatialResults,environmentCacheHits,environmentCacheMisses,environmentEngineSamples,maintenancePasses,acceptedPairs,collisionQueries,collisionCacheHits,deferredInteractions,catchUpSteps,droppedCatchUpMicroseconds,replicationRecords,networkBytes,networkPackets");
        for (int sampleIndex = 0; sampleIndex < capture.Samples.Length; sampleIndex++)
        {
            SmokePerformanceSample sample = capture.Samples[sampleIndex];
            csv.Append(sample.Sequence.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.LiveSmokeCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.AdvancedSmokeCount.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.SimulationMicroseconds.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.MotionMicroseconds.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.CollisionMicroseconds.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.InteractionMicroseconds.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.IndexRebuildMicroseconds.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.ReplicationMicroseconds.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.SpatialBucketProbes.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.SpatialCandidates.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.SpatialResults.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.EnvironmentCacheHits.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.EnvironmentCacheMisses.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.EnvironmentEngineSamples.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.MaintenancePasses.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.AcceptedPairs.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.CollisionQueries.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.CollisionCacheHits.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.DeferredInteractions.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.CatchUpSteps.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.DroppedCatchUpMicroseconds.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.ReplicationRecords.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.NetworkBytes.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.NetworkPackets.ToString(CultureInfo.InvariantCulture)).AppendLine();
        }

        return csv.ToString();
    }

    private static string BuildSummaryJson(SmokePerformanceCapture capture, SmokePerformanceSessionMetadata metadata)
    {
        JObject summary = new JObject
        {
            ["schemaVersion"] = SchemaVersion,
            ["name"] = capture.Name,
            ["complete"] = !capture.IsIncomplete,
            ["overflowed"] = capture.DroppedSampleCount > 0 || capture.DroppedMarkerCount > 0,
            ["sampleCount"] = capture.Samples.Length,
            ["sampleCapacity"] = capture.SampleCapacity,
            ["markerCount"] = capture.Markers.Length,
            ["markerCapacity"] = capture.MarkerCapacity,
            ["overflowedSampleCount"] = capture.DroppedSampleCount,
            ["overflowedMarkerCount"] = capture.DroppedMarkerCount,
            ["incompleteReasons"] = BuildIncompleteReasons(capture),
            ["startedAtUtc"] = capture.StartedAtUtc,
            ["stoppedAtUtc"] = capture.StoppedAtUtc,
            ["durationMilliseconds"] = Math.Max(0, (capture.StoppedAtUtc - capture.StartedAtUtc).TotalMilliseconds),
            ["metadata"] = BuildMetadata(metadata),
            ["markers"] = BuildMarkers(capture),
            ["timing"] = BuildTiming(capture)
        };

        return JsonConvert.SerializeObject(summary, Formatting.Indented);
    }

    private static string BuildMetadataJson(SmokePerformanceSessionMetadata metadata)
    {
        return JsonConvert.SerializeObject(BuildMetadata(metadata), Formatting.Indented);
    }

    private static JObject BuildMetadata(SmokePerformanceSessionMetadata metadata)
    {
        return new JObject
        {
            ["schemaVersion"] = SchemaVersion,
            ["scenario"] = metadata.ScenarioName,
            ["smokeCount"] = metadata.SmokeCount,
            ["gameVersion"] = metadata.GameVersion,
            ["modVersion"] = metadata.ModVersion,
            ["gitCommit"] = metadata.GitCommit,
            ["sampleCadenceMilliseconds"] = metadata.SampleCadenceMilliseconds.HasValue
                ? metadata.SampleCadenceMilliseconds.Value
                : JValue.CreateNull()
        };
    }

    private static JArray BuildMarkers(SmokePerformanceCapture capture)
    {
        JArray markers = new JArray();
        for (int markerIndex = 0; markerIndex < capture.Markers.Length; markerIndex++)
        {
            SmokePerformanceMarker marker = capture.Markers[markerIndex];
            markers.Add(new JObject
            {
                ["name"] = marker.Name,
                ["sequence"] = marker.Sequence
            });
        }

        return markers;
    }

    private static JArray BuildIncompleteReasons(SmokePerformanceCapture capture)
    {
        JArray reasons = new JArray();
        if (capture.Samples.Length == 0)
        {
            reasons.Add("noSamples");
        }

        if (capture.DroppedSampleCount > 0)
        {
            reasons.Add("sampleBufferOverflow");
        }

        if (capture.DroppedMarkerCount > 0)
        {
            reasons.Add("markerBufferOverflow");
        }

        return reasons;
    }

    private static JObject BuildTiming(SmokePerformanceCapture capture)
    {
        if (capture.Samples.Length == 0)
        {
            return new JObject { ["available"] = false };
        }

        SmokePerformanceTimingSummary timing = SmokePerformanceSummary.ForSimulation(capture);
        return new JObject
        {
            ["available"] = true,
            ["simulationMicroseconds"] = new JObject
            {
                ["average"] = timing.AverageMicroseconds,
                ["p50"] = timing.P50Microseconds,
                ["p95"] = timing.P95Microseconds,
                ["p99"] = timing.P99Microseconds,
                ["max"] = timing.MaximumMicroseconds
            }
        };
    }
}
