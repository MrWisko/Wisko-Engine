using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Wisko.Tests.Gui;

/// <summary>
/// Whether this desktop can give the GUI suite meaningful frame timings. The suite keeps the display awake while it runs
/// (SetThreadExecutionState, as a video player does; no input is simulated and no setting changes), and before it
/// starts it checks that the compositor is composing at a real display rate, that the session is not locked and that
/// it is not a remote session. A display that is already off cannot be woken this way: then the suite says so plainly,
/// instead of failing the frame-pacing checks with a misleading frame rate.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed record DisplayConditions(double CompositorHz, bool Locked, bool Remote)
{
    private const uint EsContinuous = 0x80000000;
    private const uint EsSystemRequired = 0x00000001;
    private const uint EsDisplayRequired = 0x00000002;

    public bool Suitable => CompositorHz is >= 20 and <= 500 && !Locked && !Remote;

    public string Problem => Locked ? "the session is locked"
        : Remote ? "this is a remote desktop session (frame pacing is measured on a local display)"
        : CompositorHz < 20 ? FormattableString.Invariant($"the compositor composes at {CompositorHz:F1} Hz: the display is off or asleep (wake it and run again)")
        : CompositorHz > 500 ? "the compositor is not composing (DwmFlush returns at once)"
        : string.Empty;

    public override string ToString() => FormattableString.Invariant(
        $"display conditions: compositor {CompositorHz:F1} Hz, {(Locked ? "locked" : "unlocked")}, {(Remote ? "remote" : "local")} session");

    /// <summary>Keeps the display and the computer awake until disposed (this thread's execution state).</summary>
    /// <summary>
    /// Keeps the display on while the GUI tests run (a request for this process only, like a video player's; no Windows
    /// setting changes) and, when the display is already asleep, wakes it the way a user does: one mouse event that
    /// moves nothing. Long unattended runs used to start after the screen had gone to sleep, so frames were paced at
    /// about 4 Hz and timing checks failed (Wisko 1.0.0 regression investigation). A locked session is not unlocked:
    /// the display-conditions check still reports it.
    /// </summary>
    public static IDisposable KeepAwake()
    {
        SetThreadExecutionState(EsContinuous | EsSystemRequired | EsDisplayRequired);
        var before = Inspect();
        if (before.CompositorHz < 20 && !before.Locked && !before.Remote)
        {
            var clock = Stopwatch.StartNew();
            var after = before;
            while (clock.Elapsed.TotalSeconds < 10 && after.CompositorHz < 20)
            {
                NudgeMouse();
                Thread.Sleep(500);
                after = Inspect();
            }

            Console.WriteLine(FormattableString.Invariant(
                $"[Display] the display was asleep ({before.CompositorHz:F1} Hz); woken with a zero-distance mouse event: now {after.CompositorHz:F1} Hz after {clock.Elapsed.TotalSeconds:F1} s"));
        }

        return new Release();
    }

    // A relative mouse move of 0 by 0: Windows counts it as user input (the display wakes, the idle timer restarts), and
    // the pointer does not move.
    private static void NudgeMouse()
    {
        var input = new Input { Type = 0 /* INPUT_MOUSE */, Mouse = new MouseInput { Dx = 0, Dy = 0, Flags = 0x0001 /* MOUSEEVENTF_MOVE */ } };
        SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public MouseInput Mouse;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    /// <summary>30 compositor waits timed, the lock state and the session type.</summary>
    public static DisplayConditions Inspect()
    {
        const int frames = 30;
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < frames; i++)
        {
            DwmFlush();
        }

        var hz = frames / clock.Elapsed.TotalSeconds;
        var desktop = OpenInputDesktop(0, false, 0x0100 /* DESKTOP_SWITCHDESKTOP */);
        var locked = desktop == IntPtr.Zero;
        if (!locked)
        {
            CloseDesktop(desktop);
        }

        return new DisplayConditions(hz, locked, GetSystemMetrics(0x1000 /* SM_REMOTESESSION */) != 0);
    }

    private sealed class Release : IDisposable
    {
        public void Dispose() => SetThreadExecutionState(EsContinuous);
    }

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);

    [DllImport("user32.dll")]
    private static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
