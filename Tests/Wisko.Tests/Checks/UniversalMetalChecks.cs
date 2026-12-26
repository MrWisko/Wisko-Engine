using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Backend;
using Wisko.Engine.Rendering.Backend.Bgfx;
using Wisko.Engine.Rendering.Universal;

namespace Wisko.Tests.Checks;

/// <summary>
/// Universal Graphics M2, headless on every OS (no GPU): the Metal backend's decisions that can be checked without
/// Metal: eligibility, the crash-loop sentinel, the wrap-mode sampler mapping, the CPU mip chain, the shader text that
/// must stay equal to OpenGL's (grade, shadow taps), MSL extraction, and the capabilities the panels see.
/// </summary>
internal static class UniversalMetalChecks
{
    public static void Eligibility(TestReport report)
    {
        var m1 = new MetalFacts(true, true, new Version(15, 0), 7, true, true, true, 5_000_000_000, 8L << 30);
        report.Check("Eligibility: an M1 Mac with macOS 15 and 8 GB is eligible", UniversalEligibility.Check(m1) is null, UniversalEligibility.Check(m1));
        (string Name, MetalFacts Facts, string Expect)[] cases =
        [
            ("an Intel Mac", m1 with { IsArm64 = false }, "Apple silicon"),
            ("macOS 14", m1 with { OsVersion = new Version(14, 7) }, "older than macOS 15"),
            ("an Apple6 GPU", m1 with { AppleGpuFamily = 6 }, "older than the M1"),
            ("no GPU family", m1 with { AppleGpuFamily = 0 }, "no Apple GPU family"),
            ("no RGBA16F MSAA targets", m1 with { Rgba16fRenderTargetMsaa = false }, "RGBA16F"),
            ("no 32-bit depth", m1 with { Depth32fStencil8 = false }, "32-bit depth"),
            ("no RGBA32F sampling", m1 with { Rgba32fSampled = false }, "RGBA32F"),
            ("7 GB of memory", m1 with { PhysicalMemoryBytes = 7_000_000_000 }, "8 GB"),
        ];
        foreach (var (name, facts, expect) in cases)
        {
            var reason = UniversalEligibility.Check(facts);
            report.Check($"Eligibility: {name} is not eligible, with its reason", reason is not null && reason.Contains(expect, StringComparison.Ordinal), reason);
        }
    }

    public static void Sentinel(TestReport report, string work)
    {
        Directory.CreateDirectory(work);
        var path = Path.Combine(work, "prefs", UniversalHealth.FileName);
        var health = new UniversalHealth(path);
        var none = health.Read().State;
        health.MarkStarting("1.0.0-test");
        var starting = health.Read();
        health.MarkHealthy("1.0.0-test");
        var healthy = health.Read().State;
        health.RecordFatal("1.0.0-test", "bgfx 0x00000001 (InvalidShader): test");
        var fatal = health.Read();
        health.Clear();
        var cleared = health.Read().State;
        File.WriteAllText(path, "{ not json");
        var garbage = health.Read().State;
        File.WriteAllText(path, "[1, 2]");
        var array = health.Read().State;
        report.Check("Sentinel: none -> starting -> healthy; the folder is created; the build is recorded",
            none == UniversalHealthState.None && starting.State == UniversalHealthState.Starting && starting.Build == "1.0.0-test" && healthy == UniversalHealthState.Healthy);
        report.Check("Sentinel: a bgfx fatal error leaves 'starting' with the error recorded; Try Again clears it",
            fatal.State == UniversalHealthState.Starting && fatal.LastFatal == "bgfx 0x00000001 (InvalidShader): test" && cleared == UniversalHealthState.None);
        report.Check("Sentinel: an unreadable file counts as no record (never throws)", garbage == UniversalHealthState.None && array == UniversalHealthState.None);
    }

    public static void Backend(TestReport report)
    {
        // The 9 wrap combinations (U + 3 x V: 0 repeat, 1 clamp, 2 mirror) as bgfx sampler flags, like the 9 GL samplers.
        var ok = true;
        var detail = new StringBuilder();
        for (var wrap = 0; wrap < 9; wrap++)
        {
            var flags = BgfxUniversalBackend.WrapFlags(wrap);
            uint expected = (wrap % 3) switch { 1 => (uint)global::Bgfx.bgfx.SamplerFlags.UClamp, 2 => (uint)global::Bgfx.bgfx.SamplerFlags.UMirror, _ => 0u }
                | (wrap / 3) switch { 1 => (uint)global::Bgfx.bgfx.SamplerFlags.VClamp, 2 => (uint)global::Bgfx.bgfx.SamplerFlags.VMirror, _ => 0u };
            ok &= flags == expected;
            detail.Append(CultureInfo.InvariantCulture, $"{wrap}:{flags:x} ");
        }

        report.Check("Metal samplers: the 9 wrap combinations map to bgfx U/V clamp and mirror flags (repeat: none)",
            ok && BgfxUniversalBackend.WrapFlags(0) == 0 && BgfxUniversalBackend.WrapFlags(GpuMaterial.PackWrap(0, Engine.Assets.Importing.TextureWrap.Mirror, Engine.Assets.Importing.TextureWrap.Clamp) & 15) != 0,
            detail.ToString());

        // CPU mips: every level down to 1x1; sRGB colour averaged in linear light (black + white -> 188, not 128).
        var pixels = new byte[4 * 1 * 4];
        for (var i = 0; i < 4; i++)
        {
            var v = (byte)(i % 2 == 0 ? 0 : 255);
            pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = v;
            pixels[i * 4 + 3] = 255;
        }

        var srgb = BgfxUniversalTexture.MipChain(pixels, 4, 1, srgb: true, out var total);
        var linear = BgfxUniversalTexture.MipChain(pixels, 4, 1, srgb: false, out _);
        report.Check("Metal textures: a full CPU mip chain (4x1 -> 2x1 -> 1x1), sRGB averaged in linear light, data averaged as is",
            srgb.Count == 3 && srgb[1].Length == 8 && srgb[2].Length == 4 && total == 16 + 8 + 4
            && srgb[1][0] == 188 && srgb[1][3] == 255 && linear[1][0] == 128,
            $"levels {srgb.Count} ({string.Join("/", srgb.Select(l => l.Length))}, total {total}); sRGB {string.Join(",", srgb[1])}, linear {linear[1][0]}");

        // MSL extraction: the code may start with SPIRV-Cross's #pragma lines; the size just before it must fit.
        var code = "#pragma clang diagnostic ignored \"-Wmissing-prototypes\"\n#include <metal_stdlib>\nusing namespace metal;\n";
        var bin = new List<byte>(Encoding.ASCII.GetBytes("FSH\x0c header u_x"));
        bin.AddRange(BitConverter.GetBytes(code.Length));
        bin.AddRange(Encoding.ASCII.GetBytes(code));
        bin.AddRange([0, 0, 0]);
        var plain = new List<byte>(Encoding.ASCII.GetBytes("VSH\x0c"));
        var plainCode = "#include <metal_stdlib>\nvertex x;\n";
        plain.AddRange(BitConverter.GetBytes(plainCode.Length));
        plain.AddRange(Encoding.ASCII.GetBytes(plainCode));
        report.Check("MSL extraction: code starting with #pragma lines and code starting with #include are both found; none in other data",
            MetalGpu.ExtractMsl([.. bin]) == code && MetalGpu.ExtractMsl([.. plain]) == plainCode && MetalGpu.ExtractMsl(Encoding.ASCII.GetBytes("no shader here")) is null);

        report.Check("bgfx fatal codes are named in the log", BgfxCallback.CodeName(1) == "InvalidShader" && BgfxCallback.CodeName(4) == "DeviceLost" && BgfxCallback.CodeName(99) == "Unknown");
    }

    public static void ShaderText(TestReport report)
    {
        var root = ShaderToolchainChecks.RepositoryRoot();
        var gl = File.ReadAllText(Path.Combine(root, "Engine", "Rendering", "Universal", "Shaders", "common.glsl")).Replace("\r\n", "\n");
        var metal = File.ReadAllText(Path.Combine(root, "Engine", "Rendering", "Backend", "Bgfx", "Shaders", "universal", "universal.sh")).Replace("\r\n", "\n");
        static string Functions(string text) => text[text.IndexOf("vec3 gradeLinear(", StringComparison.Ordinal)..].Trim();
        var glFunctions = Functions(gl).Replace("uOutput", "u_output").Replace("uWhiteBalance", "u_whiteBalance.rgb");
        report.Check("The Metal output grade (universal.sh) is OpenGL's gradeLinear and finalizeColor word for word, apart from the uniform names",
            glFunctions == Functions(metal), glFunctions == Functions(metal) ? null : "they differ");

        var surface = File.ReadAllText(Path.Combine(root, "Engine", "Rendering", "Universal", "Shaders", "surface.frag"));
        var metalSurface = File.ReadAllText(Path.Combine(root, "Engine", "Rendering", "Backend", "Bgfx", "Shaders", "universal", "fs_u_surface.sc"));
        static string[] Taps(string text)
        {
            var start = text.IndexOf("kTaps[16]", StringComparison.Ordinal);
            var end = text.IndexOf(';', start);
            return [.. Regex.Matches(text[start..end], @"-?\d+\.\d+").Select(m => m.Value)];
        }

        var glTaps = Taps(surface);
        var metalTaps = Taps(metalSurface);
        report.Check("The Metal shadow tap table has OpenGL's 32 numbers in the same order", glTaps.Length == 32 && glTaps.SequenceEqual(metalTaps),
            $"{glTaps.Length} vs {metalTaps.Length}");
    }

    public static void Capabilities(TestReport report)
    {
        var metal = RendererCapabilities.For(RenderBackendKind.Bgfx, universalCanStart: true, metalUniversalRequested: true, metalReason: null);
        var failed = RendererCapabilities.For(RenderBackendKind.Bgfx, universalCanStart: false, metalUniversalRequested: true, metalReason: "eligibility: test");
        var off = RendererCapabilities.For(RenderBackendKind.Bgfx, universalCanStart: true, metalUniversalRequested: false, metalReason: null);
        var gl = RendererCapabilities.For(RenderBackendKind.OpenGL, universalCanStart: true, metalUniversalRequested: true, metalReason: "x");
        report.Check("Capabilities: Metal with Universal draws Universal (no camera feeds until M7); a failure shows its reason; the flag off is Classic as in 0.1.0; OpenGL unchanged",
            metal is { UniversalRenderer: true, CameraFeeds: false, ClassicReason: null }
            && failed is { UniversalRenderer: false } && failed.ClassicReason!.Contains("eligibility: test", StringComparison.Ordinal)
            && off == RendererCapabilities.MetalClassic && gl == RendererCapabilities.Full,
            $"{metal.ClassicReason ?? "Universal"} | {failed.ClassicReason} | {off.ClassicReason}");
    }
}
