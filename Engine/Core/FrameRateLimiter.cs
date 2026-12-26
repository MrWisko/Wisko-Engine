using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Wisko.Engine.Core;

/// <summary>
/// An optional frame rate cap for standalone games: after each present the window thread waits until
/// the next frame's start time. The wait sleeps on a high-resolution waitable timer (Windows 10 1803 and later) and
/// spins only for the last half millisecond, so a capped game does not keep a CPU core busy. A frame that ran late
/// starts the schedule again from now (no burst of catch-up frames).
/// </summary>
internal sealed class FrameRateLimiter : IDisposable
{
    private const double SpinSeconds = 0.0005;

    private readonly long _period;
    private readonly IntPtr _timer;
    private long _next;

    public FrameRateLimiter(int framesPerSecond)
    {
        FramesPerSecond = global::System.Math.Clamp(framesPerSecond, 10, 1000);
        _period = Stopwatch.Frequency / FramesPerSecond;
        if (OperatingSystem.IsWindows())
        {
            // CREATE_WAITABLE_TIMER_HIGH_RESOLUTION (0x2) with TIMER_ALL_ACCESS; zero when the OS refuses it.
            _timer = CreateWaitableTimerExW(IntPtr.Zero, null, 0x2, 0x1F0003);
        }
    }

    public int FramesPerSecond { get; }

    /// <summary>Call right after the frame was presented.</summary>
    public void AfterPresent()
    {
        var now = Stopwatch.GetTimestamp();
        if (_next == 0 || now - _next > _period)
        {
            // First frame, or a frame that ran late: the schedule restarts from now.
            _next = now + _period;
            return;
        }

        var remaining = (_next - now) / (double)Stopwatch.Frequency;
        if (remaining > SpinSeconds)
        {
            Sleep(remaining - SpinSeconds);
        }

        while (Stopwatch.GetTimestamp() < _next)
        {
            Thread.SpinWait(20);
        }

        _next += _period;
    }

    public void Dispose()
    {
        if (_timer != IntPtr.Zero)
        {
            CloseHandle(_timer);
        }
    }

    private void Sleep(double seconds)
    {
        if (_timer != IntPtr.Zero)
        {
            // Relative due time in 100 ns units (negative).
            var due = -(long)(seconds * 10_000_000d);
            if (SetWaitableTimerEx(_timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0)
                && WaitForSingleObject(_timer, 1000) == 0)
            {
                return;
            }
        }

        Thread.Sleep(TimeSpan.FromSeconds(seconds));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, string? name, uint flags, uint access);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWaitableTimerEx(IntPtr timer, ref long dueTime, int period, IntPtr completion, IntPtr argument, IntPtr wakeContext, uint tolerableDelay);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
