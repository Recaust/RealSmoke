using System;
using System.Diagnostics;
using RealSmoke.Smoke.Simulation;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace RealSmoke;

public sealed class SmokePerformanceCaptureService
{
    private const int SampleCapacity = 100000;
    private const int MarkerCapacity = 64;
    private const int SampleCadenceMilliseconds = 500;
    private const string ResultDirectoryName = "RealSmokePerf";
    private const string UnavailableGitCommit = "unavailable";

    private readonly ICoreServerAPI serverApi;
    private readonly SmokeController smokeController;
    private readonly SmokePerformanceRecorder recorder = new SmokePerformanceRecorder(SampleCapacity, MarkerCapacity);
    private readonly SmokePerformanceCaptureWriter writer = new SmokePerformanceCaptureWriter();
    private readonly SmokePerformanceBaselineMonitor monitor;

    public SmokePerformanceCaptureService(ICoreServerAPI serverApi, SmokeController smokeController)
    {
        this.serverApi = serverApi;
        this.smokeController = smokeController;
        monitor = new SmokePerformanceBaselineMonitor(recorder, new SmokePerformanceBaselineAccumulator(Stopwatch.Frequency));
        SmokePerformanceInstrumentation.Configure(monitor);
        serverApi.Event.RegisterGameTickListener(OnSampleTick, SampleCadenceMilliseconds);
    }

    public TextCommandResult Start(string captureName)
    {
        if (recorder.IsRecording)
        {
            return TextCommandResult.Error("A RealSmoke performance capture is already running.");
        }

        try
        {
            monitor.Start(captureName);
            return TextCommandResult.Success($"Started RealSmoke performance capture '{captureName}' with capacity for {recorder.SampleCapacity} samples.");
        }
        catch (ArgumentException exception)
        {
            return TextCommandResult.Error(exception.Message);
        }
    }

    public TextCommandResult Mark(string markerName)
    {
        if (!recorder.IsRecording)
        {
            return TextCommandResult.Error("No RealSmoke performance capture is running.");
        }

        try
        {
            if (!recorder.TryMark(markerName, recorder.SampleCount))
            {
                return TextCommandResult.Error("The RealSmoke performance marker buffer is full. The capture will be incomplete.");
            }

            return TextCommandResult.Success($"Marked RealSmoke performance capture at sample {recorder.SampleCount}.");
        }
        catch (ArgumentException exception)
        {
            return TextCommandResult.Error(exception.Message);
        }
    }

    public TextCommandResult Stop()
    {
        if (!recorder.IsRecording)
        {
            return TextCommandResult.Error("No RealSmoke performance capture is running.");
        }

        monitor.TryRecordSample(smokeController.ParcelCount);
        SmokePerformanceCapture capture = monitor.Stop();
        try
        {
            SmokePerformanceSessionMetadata metadata = new SmokePerformanceSessionMetadata(
                capture.Name,
                smokeController.ParcelCount,
                GameVersion.ShortGameVersion,
                serverApi.ModLoader.GetMod(ModSystem.ModId)?.Info?.Version ?? "unknown",
                UnavailableGitCommit,
                SampleCadenceMilliseconds);
            string captureDirectory = writer.Write(
                serverApi.GetOrCreateDataPath(ResultDirectoryName),
                capture,
                metadata);
            string completion = capture.IsIncomplete ? "incomplete" : "complete";
            return TextCommandResult.Success($"Wrote {completion} RealSmoke performance capture to {captureDirectory}.");
        }
        catch (Exception exception)
        {
            serverApi.Logger.Error(exception);
            return TextCommandResult.Error("RealSmoke stopped the capture but could not write its result files. See the server log.");
        }
    }

    private void OnSampleTick(float elapsedSeconds)
    {
        if (recorder.IsRecording) monitor.TryRecordSample(smokeController.ParcelCount);
    }
}
