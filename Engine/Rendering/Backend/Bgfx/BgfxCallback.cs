using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Wisko.Engine.Rendering.Backend.Bgfx;

/// <summary>
/// bgfx's callback interface (C99 <c>bgfx_callback_interface_t</c> + vtable), installed at init. Without it bgfx calls
/// <c>abort()</c> on a fatal error (a Metal shader or pipeline-state failure, a lost device) and the editor disappears
/// without a word. With it, a fatal error is logged as <c>[Fatal] bgfx 0x&lt;code&gt;: &lt;text&gt;</c>, the log is
/// flushed, the Universal health sentinel keeps the failure (so the next launch draws Classic and says why), and the
/// process exits with <see cref="FatalExitCode"/>. This is not recovery: bgfx's contract says the application must
/// terminate after a fatal error. It protects the Classic renderer too. The Universal renderer's own design keeps
/// failures from reaching bgfx in the first place (shader pre-validation, eligibility, self-test).
/// </summary>
internal static unsafe class BgfxCallback
{
    /// <summary>The exit code after a bgfx fatal error (sysexits EX_SOFTWARE).</summary>
    public const int FatalExitCode = 70;

    private static IntPtr _interface;

    /// <summary>Called with the fatal message before the process exits (the Universal health sentinel records it).</summary>
    public static Action<string>? FatalObserver { get; set; }

    /// <summary>Test hook: replaces the process exit (null: exit). Receives the exit code.</summary>
    internal static Action<int>? ExitForTests { get; set; }

    /// <summary>
    /// Receives a requested screenshot (<c>request_screen_shot</c>): width, height, top-down RGBA pixels. Benchmarks and
    /// image comparisons use it to read the back buffer.
    /// </summary>
    public static Action<int, int, byte[]>? ScreenShotObserver { get; set; }

    /// <summary>The last fatal message (tests).</summary>
    internal static string? LastFatal { get; private set; }

    /// <summary>Whether bgfx trace messages are logged (WISKO_BGFX_TRACE=1).</summary>
    private static readonly bool Trace = Environment.GetEnvironmentVariable("WISKO_BGFX_TRACE") == "1";

    /// <summary>The interface pointer for <c>Init.callback</c> (created once, never freed: bgfx may call it until exit).</summary>
    public static IntPtr Interface
    {
        get
        {
            if (_interface == IntPtr.Zero)
            {
                var vtable = (IntPtr*)NativeMemory.AllocZeroed((nuint)(12 * sizeof(IntPtr)));
                vtable[0] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, byte*, ushort, int, byte*, void>)&Fatal;
                vtable[1] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, byte*, ushort, byte*, IntPtr, void>)&TraceVargs;
                vtable[2] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, byte*, ushort, void>)&ProfilerBegin;
                vtable[3] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, byte*, ushort, void>)&ProfilerBegin;
                vtable[4] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, void>)&ProfilerEnd;
                vtable[5] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, ulong, uint>)&CacheReadSize;
                vtable[6] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, ulong, void*, uint, byte>)&CacheRead;
                vtable[7] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, ulong, void*, uint, void>)&CacheWrite;
                vtable[8] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, byte*, uint, uint, uint, int, void*, uint, byte, void>)&ScreenShot;
                vtable[9] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, uint, uint, uint, int, byte, void>)&CaptureBegin;
                vtable[10] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, void>)&ProfilerEnd;
                vtable[11] = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, void*, uint, void>)&CaptureFrame;
                var self = (IntPtr*)NativeMemory.AllocZeroed((nuint)sizeof(IntPtr));
                self[0] = (IntPtr)vtable;
                _interface = (IntPtr)self;
            }

            return _interface;
        }
    }

    /// <summary>Test hook: calls the installed fatal entry exactly as bgfx would.</summary>
    internal static void RaiseFatalForTests(int code, string text)
    {
        var vtable = *(IntPtr**)Interface;
        var fatal = (delegate* unmanaged[Cdecl]<IntPtr, byte*, ushort, int, byte*, void>)vtable[0];
        var bytes = System.Text.Encoding.UTF8.GetBytes(text + "\0");
        var file = "test\0"u8.ToArray();
        fixed (byte* message = bytes)
        fixed (byte* path = file)
        {
            fatal(Interface, path, 1, code, message);
        }
    }

    /// <summary>bgfx's fatal codes (bgfx_fatal_t).</summary>
    public static string CodeName(int code) => code switch
    {
        0 => "DebugCheck",
        1 => "InvalidShader",
        2 => "UnableToInitialize",
        3 => "UnableToCreateTexture",
        4 => "DeviceLost",
        _ => "Unknown"
    };

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Fatal(IntPtr self, byte* filePath, ushort line, int code, byte* text)
    {
        var message = Marshal.PtrToStringUTF8((IntPtr)text)?.Trim() ?? string.Empty;
        var where = Marshal.PtrToStringUTF8((IntPtr)filePath) ?? "?";
        LastFatal = message;
        try
        {
            Console.WriteLine($"[Fatal] bgfx 0x{code:x8} ({CodeName(code)}): {message} [{Path.GetFileName(where)}:{line}]");
            Console.WriteLine($"[Fatal] The renderer cannot continue after a bgfx fatal error; Wisko exits now (code {FatalExitCode}).");
            FatalObserver?.Invoke($"bgfx 0x{code:x8} ({CodeName(code)}): {message}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Fatal] while reporting the bgfx error: {ex.Message}");
        }

        try
        {
            Console.Out.Flush();
            Console.Error.Flush();
        }
        catch (IOException)
        {
        }

        if (ExitForTests is { } exit)
        {
            exit(FatalExitCode);
            return;
        }

        Exit(FatalExitCode);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void TraceVargs(IntPtr self, byte* filePath, ushort line, byte* format, IntPtr argList)
    {
        if (!Trace)
        {
            return;
        }

        var buffer = stackalloc byte[1024];
        var length = VsnPrintf(buffer, 1024, format, argList);
        var text = length > 0 ? Marshal.PtrToStringUTF8((IntPtr)buffer, global::System.Math.Min(length, 1023)) : string.Empty;
        Console.Write($"[bgfx] {text}");
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void ProfilerBegin(IntPtr self, byte* name, uint abgr, byte* filePath, ushort line)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void ProfilerEnd(IntPtr self)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static uint CacheReadSize(IntPtr self, ulong id) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte CacheRead(IntPtr self, ulong id, void* data, uint size) => 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void CacheWrite(IntPtr self, ulong id, void* data, uint size)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void ScreenShot(IntPtr self, byte* filePath, uint width, uint height, uint pitch, int format, void* data, uint size, byte yflip)
    {
        if (ScreenShotObserver is not { } observer || data == null)
        {
            return;
        }

        try
        {
            // bgfx hands over the back buffer as BGRA8 rows (pitch bytes each), bottom-up when yflip is set.
            var w = (int)width;
            var h = (int)height;
            var rgba = new byte[w * h * 4];
            var source = (byte*)data;
            var bgra = format == (int)global::Bgfx.bgfx.TextureFormat.BGRA8;
            for (var y = 0; y < h; y++)
            {
                var row = source + (yflip != 0 ? h - 1 - y : y) * pitch;
                for (var x = 0; x < w; x++)
                {
                    var o = (y * w + x) * 4;
                    rgba[o] = bgra ? row[x * 4 + 2] : row[x * 4];
                    rgba[o + 1] = row[x * 4 + 1];
                    rgba[o + 2] = bgra ? row[x * 4] : row[x * 4 + 2];
                    rgba[o + 3] = row[x * 4 + 3];
                }
            }

            observer(w, h, rgba);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Renderer] Screenshot failed: {ex.Message}");
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void CaptureBegin(IntPtr self, uint width, uint height, uint pitch, int format, byte yflip)
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void CaptureFrame(IntPtr self, void* data, uint size)
    {
    }

    [DllImport("libc", EntryPoint = "vsnprintf")]
    private static extern int VsnPrintf(byte* buffer, nuint size, byte* format, IntPtr argList);

    [DllImport("libc", EntryPoint = "_exit")]
    private static extern void Exit(int code);
}
