using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Wisko.Engine.Rendering.Backend.Bgfx;

/// <summary>
/// The Mac's Metal GPU as the Universal renderer needs to know it, through the Objective-C runtime (as
/// <see cref="MetalLayerColorSpace"/> does): its name, Apple GPU family, recommended working set and allocated memory,
/// and a compiler for pre-validating Metal shaders. Shaders are compiled exactly as bgfx compiles them (MSL source, nil
/// options), on a device of our own, so a shader Metal refuses is found and reported here instead of reaching bgfx,
/// where a failure is fatal. Compiling also warms the system's Metal shader cache for bgfx's own compile.
/// </summary>
internal static class MetalGpu
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private static IntPtr _device;

    /// <summary>The system's default Metal device (retained for the process), or zero when there is none.</summary>
    public static IntPtr Device
    {
        get
        {
            if (_device == IntPtr.Zero && OperatingSystem.IsMacOS())
            {
                try
                {
                    _device = MTLCreateSystemDefaultDevice();
                }
                catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
                {
                    _device = IntPtr.Zero;
                }
            }

            return _device;
        }
    }

    public static string Name => Device == IntPtr.Zero ? "none" : String(Msg(Device, Selector("name")));

    /// <summary>The highest Apple GPU family the device supports (7 = M1 / A14 class), 0 when none or unknown.</summary>
    public static int AppleFamily
    {
        get
        {
            if (Device == IntPtr.Zero)
            {
                return 0;
            }

            // MTLGPUFamilyApple1 = 1001 ... Apple9 = 1009 (Apple10 = 1010 where the SDK has it).
            for (var family = 12; family >= 1; family--)
            {
                if (MsgBool(Device, Selector("supportsFamily:"), 1000 + family))
                {
                    return family;
                }
            }

            return 0;
        }
    }

    /// <summary>The GPU memory Metal recommends a process stays within (bytes; 0 when unknown).</summary>
    public static long RecommendedWorkingSetBytes => Device == IntPtr.Zero ? 0 : (long)MsgULong(Device, Selector("recommendedMaxWorkingSetSize"));

    /// <summary>GPU memory this process's device has allocated (bytes; diagnostics).</summary>
    public static long CurrentAllocatedBytes => Device == IntPtr.Zero ? 0 : (long)MsgULong(Device, Selector("currentAllocatedSize"));

    /// <summary>
    /// Compiles MSL as bgfx does (nil compile options). Null when it compiles; otherwise Metal's error text.
    /// </summary>
    public static string? Validate(string msl, out double milliseconds)
    {
        milliseconds = 0;
        if (Device == IntPtr.Zero)
        {
            return "no Metal device";
        }

        var pool = objc_autoreleasePoolPush();
        try
        {
            var source = MsgString(Class("NSString"), Selector("stringWithUTF8String:"), msl);
            var clock = Stopwatch.StartNew();
            var library = SendLibrary(Device, Selector("newLibraryWithSource:options:error:"), source, IntPtr.Zero, out var error);
            milliseconds = clock.Elapsed.TotalMilliseconds;
            if (library == IntPtr.Zero)
            {
                var message = error == IntPtr.Zero ? string.Empty : String(Msg(error, Selector("localizedDescription")));
                return string.IsNullOrWhiteSpace(message) ? "unknown Metal compiler error" : message.Trim();
            }

            Msg(library, Selector("release"));
            return null;
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    /// <summary>
    /// The MSL text inside a bgfx Metal shader binary (API 163: header, uniforms, then the code size and the code). The
    /// code starts with "#include &lt;metal_stdlib&gt;", or with SPIRV-Cross's "#pragma clang diagnostic" lines when the
    /// shader uses arrays; the 32-bit size just before it must fit the file. Null when there is no such code.
    /// </summary>
    public static string? ExtractMsl(byte[] bin)
    {
        var start = -1;
        foreach (var marker in new[] { "#pragma clang"u8.ToArray(), "#include <metal_stdlib>"u8.ToArray() })
        {
            var at = bin.AsSpan().IndexOf(marker);
            if (at >= 4 && (start < 0 || at < start) && BitConverter.ToInt32(bin, at - 4) is var size && size > 0 && at + size <= bin.Length)
            {
                start = at;
            }
        }

        if (start < 0)
        {
            return null;
        }

        var length = BitConverter.ToInt32(bin, start - 4);
        var text = Encoding.UTF8.GetString(bin, start, length).TrimEnd('\0');
        return text.Contains("#include <metal_stdlib>", StringComparison.Ordinal) ? text : null;
    }

    [DllImport("/System/Library/Frameworks/Metal.framework/Metal")]
    private static extern IntPtr MTLCreateSystemDefaultDevice();

    [DllImport(ObjC)]
    private static extern IntPtr objc_autoreleasePoolPush();

    [DllImport(ObjC)]
    private static extern void objc_autoreleasePoolPop(IntPtr pool);

    [DllImport(ObjC, EntryPoint = "objc_getClass")]
    private static extern IntPtr Class(string name);

    [DllImport(ObjC, EntryPoint = "sel_registerName")]
    private static extern IntPtr Selector(string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Msg(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr MsgString(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string argument);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool MsgBool(IntPtr receiver, IntPtr selector, long argument);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern ulong MsgULong(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendLibrary(IntPtr device, IntPtr selector, IntPtr source, IntPtr options, out IntPtr error);

    private static string String(IntPtr nsString) =>
        nsString == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(Msg(nsString, Selector("UTF8String"))) ?? string.Empty;
}
