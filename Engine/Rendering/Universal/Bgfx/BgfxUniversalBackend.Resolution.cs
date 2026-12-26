using System.Diagnostics;
using Wisko.Engine.Graphics;
using Wisko.Engine.Rendering.Backend.Bgfx;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// The adaptive internal 3D resolution on Metal (architecture §2.8, <see cref="ResolutionPolicy"/>): the scene renders
/// at framebuffer size x a ladder step chosen on events only (project open, quality or setting change, a resize settled
/// for 250 ms, a display change), never per frame. While a resize is still settling, frames keep the previous targets
/// (drawn at the new camera aspect, composited scaled), so a drag does not reallocate per step and the look stays.
/// Every change is logged once.
/// </summary>
internal sealed partial class BgfxUniversalBackend
{
    private readonly ResolutionDebouncer _resizeDebouncer = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private ResolutionChoice? _resolution;
    private (int Width, int Height, float Dpi) _lastWindow;
    private (QualityLevel, QualitySettings, RenderResolutionPreference, bool, int, bool) _lastResolutionKey;
    private bool _resizePending;
    private float _stepCap = 1f;
    private (int Width, int Height) _lastSize;

    /// <summary>Test hook (fault injection F8): the next n scene-target creations fail as if out of GPU memory.</summary>
    internal static int TargetFailuresForTests { get; set; }

    /// <summary>Test hook (fault injection F9): the display's backing scale as if the window moved to another display.</summary>
    internal static float? DisplayScaleForTests { get; set; }

    /// <summary>Test hook (fault injection F8): releases the scene targets, so the next frame allocates them again.</summary>
    internal void DropTargetsForTests() => _targets.Dispose();

    /// <summary>
    /// Runtime degradation after scene-target allocation failures (fallback design F8): 0 none; 1 the 3D resolution one
    /// step down; 2 also MSAA off; 3 the Universal renderer stops for this session and Classic draws.
    /// </summary>
    public int Degradation { get; private set; }

    /// <summary>Set when the Universal renderer can no longer draw this session (the third failure): the reason.</summary>
    public string? RuntimeFailure { get; private set; }

    /// <summary>Frames drawn into the previous targets while a resize settled (resize checks).</summary>
    public int SettlingFrames { get; private set; }

    /// <summary>Successful scene-target (re)allocations since start (resize and no-flicker checks).</summary>
    public int TargetAllocations { get; private set; }

    /// <summary>MSAA as drawn: the quality's, unless a runtime failure turned it off.</summary>
    private bool MsaaNow => _plan.Msaa && Degradation < 2;

    // A scene-target allocation failed: degrade one level, logged once per level (never silent).
    private void TargetsFailed(int width, int height)
    {
        Degradation++;
        switch (Degradation)
        {
            case 1:
                _stepCap = ResolutionPolicy.StepBelow(_resolution?.Step ?? 1f);
                _resolution = null; // choose again under the cap
                Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"[Graphics] Universal (Metal): the {width}x{height} 3D targets could not be allocated; 3D resolution limited to {_stepCap * 100f:0.#}% for this session"));
                break;
            case 2:
                _resolution = null;
                Console.WriteLine($"[Graphics] Universal (Metal): the {width}x{height} 3D targets could not be allocated again; MSAA off for this session");
                break;
            default:
                RuntimeFailure = $"the 3D targets could not be allocated ({width}x{height}, three attempts)";
                _targets.Dispose();
                Console.WriteLine($"[Graphics] Universal (Metal) stopped: {RuntimeFailure}; drawing Classic for this session");
                break;
        }
    }

    /// <summary>The current internal 3D resolution (null before the first post-processed frame).</summary>
    public ResolutionChoice? Resolution => _resolution;

    /// <summary>Changes of the internal 3D resolution since start (no-flicker checks).</summary>
    public int ResolutionChanges { get; private set; }

    /// <summary>The GPU class for the resolution budgets, from the Metal device's name (measured budgets: M6).</summary>
    internal static GpuTier TierOf(string deviceName) =>
        deviceName.Contains(" Max", StringComparison.Ordinal) || deviceName.Contains(" Ultra", StringComparison.Ordinal) ? GpuTier.Max
        : deviceName.Contains(" Pro", StringComparison.Ordinal) ? GpuTier.Pro
        : GpuTier.Base;

    internal static RenderResolutionSetting SettingOf(RenderResolutionPreference preference) => preference switch
    {
        RenderResolutionPreference.Native => RenderResolutionSetting.Native,
        RenderResolutionPreference.Percent88 => RenderResolutionSetting.Fixed(88),
        RenderResolutionPreference.Percent75 => RenderResolutionSetting.Fixed(75),
        RenderResolutionPreference.Percent63 => RenderResolutionSetting.Fixed(63),
        RenderResolutionPreference.Percent50 => RenderResolutionSetting.Fixed(50),
        _ => RenderResolutionSetting.Auto
    };

    /// <summary>
    /// The internal size for this frame, or null when a resize is still settling (keep the previous targets).
    /// </summary>
    private (int Width, int Height)? ChooseResolution(int windowWidth, int windowHeight, ResolutionContext context)
    {
        var now = _clock.Elapsed.TotalSeconds;
        if (DisplayScaleForTests is { } displayScale)
        {
            context = context with { DpiScale = displayScale };
        }

        var window = (windowWidth, windowHeight, context.DpiScale);
        var key = (context.Quality, _plan.Quality, context.Preference, MsaaNow, _plan.BloomLevels, _plan.AmbientOcclusion);
        var input = new ResolutionInput(windowWidth, windowHeight, context.DpiScale, context.Quality, _plan.Quality, MsaaNow, _plan.BloomLevels,
            _plan.AmbientOcclusion, TierOf(MetalGpu.Name), MetalGpu.RecommendedWorkingSetBytes, SettingOf(context.Preference));
        ResolutionChoice? next = null;
        if (_resolution is null || !key.Equals(_lastResolutionKey))
        {
            // First frame, or the quality / setting changed: choose now.
            next = ResolutionPolicy.Choose(input);
            _resizePending = false;
        }
        else if (window != _lastWindow)
        {
            _resizeDebouncer.Resized(now);
            _resizePending = true;
        }

        _lastWindow = window;
        _lastResolutionKey = key;
        if (_resizePending)
        {
            if (!_resizeDebouncer.Due(now))
            {
                return null;
            }

            _resizePending = false;
            next = ResolutionPolicy.Update(input, _resolution);
        }

        if (next is { } unlimited && _stepCap < 1f)
        {
            next = ResolutionPolicy.Capped(input, unlimited, _stepCap);
        }

        if (next is { } chosen && chosen != _resolution)
        {
            var changed = chosen.Width != _lastSize.Width || chosen.Height != _lastSize.Height;
            _resolution = chosen;
            _lastSize = (chosen.Width, chosen.Height);
            if (changed)
            {
                ResolutionChanges++;
                Console.WriteLine(ResolutionPolicy.Describe(chosen, windowWidth, windowHeight));
            }
        }

        return (_resolution!.Value.Width, _resolution.Value.Height);
    }
}

/// <summary>What the editor tells the Metal backend about the 3D resolution each frame.</summary>
internal readonly record struct ResolutionContext(float DpiScale, QualityLevel Quality, RenderResolutionPreference Preference)
{
    public static ResolutionContext Default => new(1f, QualityLevel.Medium, RenderResolutionPreference.Auto);
}
