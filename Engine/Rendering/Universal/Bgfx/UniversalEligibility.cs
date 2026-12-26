namespace Wisko.Engine.Rendering.Universal;

/// <summary>What eligibility looks at (gathered from the OS, Metal and bgfx; plain values so it is testable headless).</summary>
internal readonly record struct MetalFacts(
    bool IsMacOS,
    bool IsArm64,
    Version OsVersion,
    int AppleGpuFamily,
    bool Rgba16fRenderTargetMsaa,
    bool Depth32fStencil8,
    bool Rgba32fSampled,
    long RecommendedWorkingSetBytes,
    long PhysicalMemoryBytes);

/// <summary>
/// Whether this Mac can draw the Universal renderer on Metal (fallback design §3 L0): Apple Silicon, macOS 15 or later,
/// an Apple7-class GPU or newer (M1 and later), the target formats Universal uses (RGBA16F render targets with 4x MSAA,
/// 32-bit depth with stencil, RGBA32F textures for light and bone data) and at least 8 GB of memory. One reason when not.
/// </summary>
internal static class UniversalEligibility
{
    public static readonly Version MinimumMacOS = new(15, 0);

    public const int MinimumAppleFamily = 7;

    /// <summary>8 GB, with a little allowance for memory the system reports below the marketed size.</summary>
    public const long MinimumMemoryBytes = 7_500_000_000L;

    /// <summary>Null when eligible; otherwise the reason, for the log and the Rendering panel.</summary>
    public static string? Check(in MetalFacts facts)
    {
        if (!facts.IsMacOS || !facts.IsArm64)
        {
            return "the Universal renderer on Metal needs a Mac with Apple silicon";
        }

        if (facts.OsVersion < MinimumMacOS)
        {
            return $"macOS {facts.OsVersion.Major}.{facts.OsVersion.Minor} is older than macOS {MinimumMacOS.Major} (needed for the Universal renderer)";
        }

        if (facts.AppleGpuFamily < MinimumAppleFamily)
        {
            return facts.AppleGpuFamily == 0
                ? "no Apple GPU family was reported by Metal"
                : $"the GPU (Apple{facts.AppleGpuFamily}) is older than the M1 (Apple{MinimumAppleFamily})";
        }

        if (!facts.Rgba16fRenderTargetMsaa)
        {
            return "the GPU does not render RGBA16F targets with multisampling";
        }

        if (!facts.Depth32fStencil8)
        {
            return "the GPU has no 32-bit depth with stencil";
        }

        if (!facts.Rgba32fSampled)
        {
            return "the GPU cannot sample RGBA32F textures";
        }

        if (facts.PhysicalMemoryBytes > 0 && facts.PhysicalMemoryBytes < MinimumMemoryBytes)
        {
            return $"{facts.PhysicalMemoryBytes / 1_000_000_000.0:0.#} GB of memory is less than the 8 GB the Universal renderer needs";
        }

        return null;
    }
}
