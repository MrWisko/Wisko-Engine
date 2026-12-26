using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

// Wisko Metal shader probe (macOS). For every bgfx Metal binary in a folder (default: the engine's compiled/metal):
// extracts the MSL text, compiles it with MTLDevice newLibraryWithSource:options:error: (nil options, as bgfx does), and
// reports the time of a first compile (a unique comment defeats the system shader cache: "cold") and a repeat ("warm").
// Then checks that a deliberately broken source comes back as an error message (no crash), and prints the device facts
// the Universal renderer's start-up checks need: GPU families, recommended working set, default math mode.
//
//   dotnet run --project tools/Wisko.MetalShaderProbe -c Release -- [--shaders <folder>] [--json <file>] [--as-shipped]
//
// --as-shipped compiles the exact shipped text instead (no unique comment): a second process doing so measures what a
// later launch of Wisko pays once the system's Metal shader cache holds them.
//
// Exit 0 when every shipped shader compiled and the broken one was refused; 1 otherwise; 2 on bad arguments.

if (!OperatingSystem.IsMacOS())
{
    Console.Error.WriteLine("The Metal shader probe runs on macOS only.");
    return 2;
}

var inv = CultureInfo.InvariantCulture;
var folder = Value("--shaders") ?? FindShaders();
var jsonPath = Value("--json");
var asShipped = args.Contains("--as-shipped");
if (folder is null || !Directory.Exists(folder))
{
    Console.Error.WriteLine("Shader folder not found; pass --shaders <folder with *.bin>.");
    return 2;
}

var pool = Objc.objc_autoreleasePoolPush();
var device = Metal.MTLCreateSystemDefaultDevice();
if (device == IntPtr.Zero)
{
    Console.Error.WriteLine("No Metal device.");
    return 1;
}

var name = Objc.String(Objc.Send(device, "name"));
var families = new List<string>();
foreach (var (family, label) in new[] { (1007L, "Apple7 (M1)"), (1008L, "Apple8 (M2)"), (1009L, "Apple9 (M3/M4)"), (1010L, "Apple10"), (2002L, "Mac2") })
{
    if (Objc.SendBool(device, "supportsFamily:", family))
    {
        families.Add(label);
    }
}

var workingSet = Objc.SendULong(device, "recommendedMaxWorkingSetSize");
var allocatedBefore = Objc.SendULong(device, "currentAllocatedSize");
var options = Objc.Send(Objc.Send(Objc.Class("MTLCompileOptions"), "alloc"), "init");
var fastMath = Objc.SendBool(options, "fastMathEnabled");
var mathMode = Objc.RespondsTo(options, "mathMode") ? Objc.SendLong(options, "mathMode").ToString(inv) : "n/a";
var languageVersion = Objc.SendULong(options, "languageVersion");
Objc.Send(options, "release");

Console.WriteLine($"device: {name}; families: {string.Join(", ", families)}");
Console.WriteLine(string.Create(inv, $"recommendedMaxWorkingSetSize: {workingSet / 1048576.0:0} MB; currentAllocatedSize at start: {allocatedBefore / 1048576.0:0.0} MB"));
Console.WriteLine($"MTLCompileOptions defaults: fastMathEnabled={fastMath}, mathMode={mathMode} (0 safe, 1 relaxed, 2 fast), languageVersion=0x{languageVersion:x}");
Console.WriteLine();
Console.WriteLine(asShipped ? "(as shipped: the first column is this process's first compile of the shipped text)" : "(unique comment per run: the first column misses every cache)");
Console.WriteLine("shader | msl bytes | first ms | repeat ms | result");

var rows = new List<string>();
var ok = true;
double coldTotal = 0, warmTotal = 0;
foreach (var file in Directory.GetFiles(folder, "*.bin").Order(StringComparer.Ordinal))
{
    var msl = ExtractMsl(File.ReadAllBytes(file));
    var shader = Path.GetFileNameWithoutExtension(file);
    if (msl is null)
    {
        Console.WriteLine($"{shader} | - | - | - | NO MSL FOUND");
        ok = false;
        continue;
    }

    var unique = asShipped ? msl : msl + $"\n// wisko probe {Guid.NewGuid():N}\n";
    var (coldMs, coldError) = Compile(device, unique);
    var (warmMs, warmError) = Compile(device, unique);
    var result = coldError ?? warmError ?? "ok";
    ok &= result == "ok";
    coldTotal += coldMs;
    warmTotal += warmMs;
    Console.WriteLine(string.Create(inv, $"{shader} | {msl.Length} | {coldMs:0.0} | {warmMs:0.00} | {result}"));
    rows.Add(string.Create(inv, $"{{\"shader\":\"{shader}\",\"msl_bytes\":{msl.Length},\"cold_ms\":{coldMs:0.###},\"warm_ms\":{warmMs:0.###},\"ok\":{(result == "ok" ? "true" : "false")}}}"));
}

Console.WriteLine(string.Create(inv, $"total | | {coldTotal:0.0} | {warmTotal:0.00} |"));

// A broken source must come back as an error, with the compiler's message, and leave the process running.
var firstMsl = Directory.GetFiles(folder, "*.bin").Select(f => ExtractMsl(File.ReadAllBytes(f))).FirstOrDefault(m => m is not null) ?? "";
var (_, brokenError) = Compile(device, firstMsl + "\nthis is not MSL;\n");
var brokenOk = brokenError is not null && brokenError.Length > 0;
ok &= brokenOk;
Console.WriteLine();
Console.WriteLine($"broken source: {(brokenOk ? "refused with an error (no crash)" : "NOT refused")}: {First(brokenError)}");
var allocatedAfter = Objc.SendULong(device, "currentAllocatedSize");
Console.WriteLine(string.Create(inv, $"currentAllocatedSize at end: {allocatedAfter / 1048576.0:0.0} MB"));

if (jsonPath is not null)
{
    File.WriteAllText(jsonPath, string.Create(inv,
        $"{{\"device\":\"{name}\",\"families\":[{string.Join(",", families.Select(f => $"\"{f}\""))}],\"recommended_max_working_set_mb\":{workingSet / 1048576.0:0},"
        + $"\"fast_math_enabled_default\":{(fastMath ? "true" : "false")},\"math_mode_default\":\"{mathMode}\",\"cold_total_ms\":{coldTotal:0.###},\"warm_total_ms\":{warmTotal:0.###},"
        + $"\"broken_source_refused\":{(brokenOk ? "true" : "false")},\"shaders\":[{string.Join(",", rows)}]}}\n"));
}

Objc.Send(device, "release");
Objc.objc_autoreleasePoolPop(pool);
return ok ? 0 : 1;

static (double Ms, string? Error) Compile(IntPtr device, string source)
{
    var pool = Objc.objc_autoreleasePoolPush();
    try
    {
        var text = Objc.NSString(source);
        var clock = Stopwatch.StartNew();
        var library = Objc.SendLibrary(device, Objc.Selector("newLibraryWithSource:options:error:"), text, IntPtr.Zero, out var error);
        var ms = clock.Elapsed.TotalMilliseconds;
        if (library == IntPtr.Zero)
        {
            var message = error == IntPtr.Zero ? "unknown error" : Objc.String(Objc.Send(error, "localizedDescription"));
            return (ms, string.IsNullOrWhiteSpace(message) ? "unknown error" : message);
        }

        Objc.Send(library, "release");
        return (ms, null);
    }
    finally
    {
        Objc.objc_autoreleasePoolPop(pool);
    }
}

// bgfx shader binary (API 163): ... uniforms ..., then the code size (uint32) and the code. For Metal the code is MSL
// text starting with "#include <metal_stdlib>", or with SPIRV-Cross's "#pragma clang diagnostic" lines (shaders with
// arrays); the size just before the code must fit the file.
static string? ExtractMsl(byte[] bin)
{
    var start = -1;
    foreach (var marker in new[] { Encoding.ASCII.GetBytes("#pragma clang"), Encoding.ASCII.GetBytes("#include <metal_stdlib>") })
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

    var text = Encoding.UTF8.GetString(bin, start, BitConverter.ToInt32(bin, start - 4)).TrimEnd('\0');
    return text.Contains("#include <metal_stdlib>", StringComparison.Ordinal) ? text : null;
}

static string First(string? text) => text is null ? "" : text.Split('\n')[0].Trim();

string? Value(string option)
{
    var i = Array.IndexOf(args, option);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static string? FindShaders()
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
    {
        var candidate = Path.Combine(d.FullName, "Engine", "Rendering", "Backend", "Bgfx", "Shaders", "compiled", "metal");
        if (Directory.Exists(candidate))
        {
            return candidate;
        }
    }

    return null;
}

internal static class Metal
{
    [DllImport("/System/Library/Frameworks/Metal.framework/Metal")]
    public static extern IntPtr MTLCreateSystemDefaultDevice();
}

internal static class Objc
{
    private const string Lib = "/usr/lib/libobjc.A.dylib";

    [DllImport(Lib)] public static extern IntPtr objc_autoreleasePoolPush();
    [DllImport(Lib)] public static extern void objc_autoreleasePoolPop(IntPtr pool);
    [DllImport(Lib, EntryPoint = "objc_getClass")] public static extern IntPtr Class(string name);
    [DllImport(Lib, EntryPoint = "sel_registerName")] public static extern IntPtr Selector(string name);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] private static extern IntPtr Msg(IntPtr receiver, IntPtr selector);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] private static extern IntPtr Msg(IntPtr receiver, IntPtr selector, IntPtr a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] private static extern IntPtr MsgString(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool MsgBool(IntPtr receiver, IntPtr selector);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool MsgBool(IntPtr receiver, IntPtr selector, long a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool MsgBoolPtr(IntPtr receiver, IntPtr selector, IntPtr a);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] private static extern ulong MsgULong(IntPtr receiver, IntPtr selector);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] private static extern long MsgLong(IntPtr receiver, IntPtr selector);
    [DllImport(Lib, EntryPoint = "objc_msgSend")] public static extern IntPtr SendLibrary(IntPtr device, IntPtr selector, IntPtr source, IntPtr options, out IntPtr error);

    public static IntPtr Send(IntPtr receiver, string selector) => Msg(receiver, Selector(selector));

    public static bool SendBool(IntPtr receiver, string selector) => MsgBool(receiver, Selector(selector));

    public static bool SendBool(IntPtr receiver, string selector, long argument) => MsgBool(receiver, Selector(selector), argument);

    public static ulong SendULong(IntPtr receiver, string selector) => MsgULong(receiver, Selector(selector));

    public static long SendLong(IntPtr receiver, string selector) => MsgLong(receiver, Selector(selector));

    public static bool RespondsTo(IntPtr receiver, string selector) => MsgBoolPtr(receiver, Selector("respondsToSelector:"), Selector(selector));

    public static IntPtr NSString(string text) => MsgString(Class("NSString"), Selector("stringWithUTF8String:"), text);

    public static string String(IntPtr nsString) =>
        nsString == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(Msg(nsString, Selector("UTF8String"))) ?? "";
}
