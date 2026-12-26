using System.Diagnostics;
using Wisko.Engine.Graphics;

namespace Wisko.Engine.Runtime;

/// <summary>
/// Frame measurements of a running game, the same way in an exported game (--measure) and in the editor's Play (the
/// Play-versus-export comparison): every frame's wall time, the renderer's CPU and GPU time of each published frame
/// (<see cref="RenderStatistics"/>: the GPU time comes from timer queries and is null where the backend has none), the
/// process's CPU time over the measured span, and the renderer's peak GPU memory. Anything not measured is reported as
/// null, never 0.
/// </summary>
public sealed class FrameMeasurement
{
    private const int MaxFrames = 1_000_000;

    private readonly List<double> _frameMs = new(capacity: 1 << 14);
    private readonly List<double> _cpuMs = new(capacity: 1 << 14);
    private readonly List<double> _gpuMs = new(capacity: 1 << 14);
    private long _lastStatisticsFrame = -1;
    private TimeSpan _cpuStart;
    private long _wallStart;
    private bool _started;
    private long _peakGpuBytes = -1;

    public int Frames => _frameMs.Count;

    /// <summary>Starts the measured span (the first <see cref="AddFrame"/> starts it otherwise).</summary>
    public void Begin()
    {
        using var process = Process.GetCurrentProcess();
        _cpuStart = process.TotalProcessorTime;
        _wallStart = Stopwatch.GetTimestamp();
        _started = true;
    }

    /// <summary>One frame: its wall time, and the renderer's GPU memory now (null when it has no such count).</summary>
    public void AddFrame(double frameMs, long? rendererGpuBytes)
    {
        if (!_started)
        {
            Begin();
        }

        if (_frameMs.Count >= MaxFrames)
        {
            return;
        }

        _frameMs.Add(frameMs);
        if (RenderStatistics.Latest is { } latest && latest.Frame != _lastStatisticsFrame)
        {
            _lastStatisticsFrame = latest.Frame;
            if (latest.FrameCpuMs is { } cpu)
            {
                _cpuMs.Add(cpu);
            }

            if (latest.GpuMs is { } gpu)
            {
                _gpuMs.Add(gpu);
            }
        }

        if (rendererGpuBytes is { } bytes)
        {
            _peakGpuBytes = global::System.Math.Max(_peakGpuBytes, bytes);
        }
    }

    /// <summary>The results (milliseconds, frames per second, percent, megabytes); unmeasured values are null.</summary>
    public Dictionary<string, object?> Results()
    {
        var frames = _frameMs.Order().ToArray();
        var cpu = _cpuMs.Order().ToArray();
        var gpu = _gpuMs.Order().ToArray();
        double? cpuOneCore = null;
        double? measuredSeconds = null;
        if (_started)
        {
            using var process = Process.GetCurrentProcess();
            var wall = Stopwatch.GetElapsedTime(_wallStart).TotalSeconds;
            measuredSeconds = Round(wall, 2);
            if (wall > 0.5)
            {
                cpuOneCore = Round((process.TotalProcessorTime - _cpuStart).TotalSeconds / wall * 100.0, 1);
            }
        }

        return new Dictionary<string, object?>
        {
            ["measuredSeconds"] = measuredSeconds,
            ["measuredFrames"] = frames.Length,
            ["averageFps"] = frames.Length == 0 ? null : Round(1000.0 / frames.Average(), 1),
            ["frameMsP50"] = Percentile(frames, 0.50),
            ["frameMsP95"] = Percentile(frames, 0.95),
            ["frameMsP99"] = Percentile(frames, 0.99),
            ["frameMsMax"] = frames.Length == 0 ? null : Round(frames[^1], 2),
            ["frameCpuMsP50"] = Percentile(cpu, 0.50),
            ["frameCpuMsP95"] = Percentile(cpu, 0.95),
            ["gpuMsP50"] = Percentile(gpu, 0.50),
            ["gpuMsP95"] = Percentile(gpu, 0.95),
            ["gpuBusyPercent"] = gpu.Length == 0 || frames.Length == 0 ? null : Round(global::System.Math.Min(100.0, gpu.Average() / frames.Average() * 100.0), 1),
            ["cpuPercentOfOneCore"] = cpuOneCore,
            ["cpuPercentOfAllCores"] = cpuOneCore is { } one ? Round(one / Environment.ProcessorCount, 1) : null,
            ["logicalProcessors"] = Environment.ProcessorCount,
            ["rendererGpuMbPeak"] = _peakGpuBytes >= 0 ? Round(_peakGpuBytes / 1048576.0, 1) : null
        };
    }

    private static double? Percentile(double[] sorted, double p) =>
        sorted.Length == 0 ? null : Round(sorted[global::System.Math.Min(sorted.Length - 1, (int)(p * sorted.Length))], 2);

    private static double Round(double value, int digits) => global::System.Math.Round(value, digits);
}
