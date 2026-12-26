using Wisko.Engine.Graphics;
using Wisko.Engine.Rendering.Backend;
using Wisko.Engine.Rendering.Universal;

namespace Wisko.Engine.Rendering;

/// <summary>
/// The renderers in the editor: the open project's Graphics.json settings, the person's editor preference (viewport
/// quality), and which renderer draws each frame. The Universal renderer draws when the project asks for it, the
/// backend is OpenGL and it started healthily; otherwise the Classic renderer draws (the macOS/bgfx build, projects
/// without a Graphics.json, or a start-up failure, which is logged and shown once).
/// </summary>
public sealed partial class Renderer
{
    private UniversalRenderer? _universal;
    private readonly GraphicsState _graphicsState = new();
    private bool _universalFrame;
    private bool _universalFailureShown;
    private readonly List<SceneObject> _environmentObjects = [];

    /// <summary>The open project's rendering settings (saved as Graphics.json).</summary>
    internal GraphicsSettings Graphics => _graphicsState.Settings;

    /// <summary>The person's editor preferences (not part of the project).</summary>
    internal EditorGraphicsPreferences EditorGraphics { get; set; } = EditorGraphicsPreferences.Default;

    /// <summary>Called when the person changes an editor preference (the host saves it).</summary>
    internal Action<EditorGraphicsPreferences>? EditorGraphicsChanged { get; set; }

    /// <summary>What is drawn: while playing, what scripts made of the project's settings (Lua Graphics; until Stop).</summary>
    internal GraphicsSettings EffectiveGraphics => _playMode.PlayGraphics ?? _graphicsState.Settings;

    /// <summary>The Universal renderer (null on bgfx); exposed for diagnostics and tests.</summary>
    internal UniversalRenderer? Universal => _universal;

    /// <summary>
    /// Development flag (Universal Graphics M2-M7, <c>--universal-metal=on</c>): on bgfx, Universal projects draw with the
    /// Universal renderer on Metal when this Mac is eligible and the renderer starts healthily. Off: Classic, as in 0.1.0.
    /// </summary>
    internal bool UniversalOnMetal { get; set; }

    /// <summary>The Universal (Metal) crash-loop sentinel file (beside the editor preferences).</summary>
    internal string? UniversalHealthPath { get; set; }

    /// <summary>Test hook (fault injection F1): eligibility answers "no".</summary>
    internal static bool ForceIneligibleForTests { get; set; }

    /// <summary>Why the Universal renderer does not draw on this Mac (eligibility, previous session; diagnostics and tests).</summary>
    internal string? UniversalMetalReason => _universalMetalReason;

    // Why Universal does not draw on this Mac (eligibility, previous session), null when it may.
    private string? _universalMetalReason;
    private UniversalHealth? _universalHealth;
    private int _universalHealthyFrames;
    private bool _universalHealthRecorded;

    /// <summary>Whether this frame is drawn by the Universal renderer (OpenGL, or Metal with the development flag).</summary>
    internal bool UsingUniversal =>
        _universal is { Healthy: true } && EffectiveGraphics.Renderer == RendererKind.Universal
        && (_backend == RenderBackendKind.OpenGL || UniversalOnMetal);

    /// <summary>
    /// The quality level the 3D View renders at: the editor preference, else the game's (scripts may change it), unless
    /// the quality safeguard applies to the project's own level on this Mac (doc 05 §5.2 rule 3).
    /// </summary>
    internal QualityLevel EffectiveQualityLevel =>
        _safeguard is { } guard && EditorGraphics.ViewportQuality == ViewportQuality.Project && EffectiveGraphics.Quality == guard.ProjectLevel
            ? guard.Level
            : EditorGraphics.EffectiveLevel(EffectiveGraphics.Quality);

    /// <summary>The open project's Id (null for a new, unsaved world): the safeguard's per-project choice is kept by it.</summary>
    internal string? ProjectId { get; set; }

    /// <summary>Test hook: the GPU (Apple family, class) the quality safeguard estimates for, instead of this Mac's.</summary>
    internal static (int AppleFamily, GpuTier Tier)? SafeguardGpuForTests { get; set; }

    /// <summary>The quality safeguard in effect for the open project (null: none), for the panel and tests.</summary>
    internal SafeguardDecision? Safeguard => _safeguard;

    private SafeguardDecision? _safeguard;
    private bool _safeguardDecided;
    private QualityLevel? _scriptQualityWarned;
    private string? _resolutionNote;

    private string? SafeguardNote => _safeguard is { } g && EditorGraphics.ViewportQuality == ViewportQuality.Project
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"3D View: {g.Level} instead of {g.ProjectLevel} on this Mac (estimated {g.EstimatedMs:0} ms at {g.Width}x{g.Height}). Change Preview to choose.")
        : null;

    /// <summary>Entering a project: its saved Graphics settings (Classic when it has none); not an undo step.</summary>
    internal void LoadGraphics(GraphicsSettings settings)
    {
        _graphicsState.Set(settings);
        _universal?.ResetProject();
        _safeguard = null;
        _safeguardDecided = false;
        _scriptQualityWarned = null;
    }

    // The quality safeguard on Metal: decided once per project open, at its first Universal frame (the framebuffer size
    // is known then); machine-local, logged with its reason, shown in the Rendering tab; never changes the project.
    private void DecideSafeguard()
    {
        if (_safeguardDecided || _backend == RenderBackendKind.OpenGL || _fbWidth <= 0)
        {
            return;
        }

        _safeguardDecided = true;
        var saved = _graphicsState.Settings;
        if (EditorGraphics.ViewportQuality != ViewportQuality.Project || (ProjectId is { } id && EditorGraphics.ViewChosenProjects.Contains(id, StringComparer.Ordinal)))
        {
            return;
        }

        _safeguard = QualitySafeguard.Check(saved.Quality, level => SafeguardInput(saved, level), SafeguardGpu.AppleFamily);
        if (_safeguard is { } g)
        {
            Console.WriteLine($"[Graphics] 3D View: {g.Level} (project {g.ProjectLevel}): quality safeguard: {g.Reason}; the project is unchanged");
            ShowToast($"Graphics: previewing at {g.Level} instead of {g.ProjectLevel} on this Mac (Environment & Graphics > Rendering)", 6f);
        }
    }

    // A script raised the quality during Play: honoured; one log line if it is above this Mac's budget.
    private void WarnScriptQuality()
    {
        var level = EffectiveGraphics.Quality;
        if (_backend == RenderBackendKind.OpenGL || _playMode.PlayGraphics is null || level == _graphicsState.Settings.Quality || _scriptQualityWarned == level)
        {
            return;
        }

        _scriptQualityWarned = level;
        if (QualitySafeguard.Check(level, l => SafeguardInput(EffectiveGraphics, l), SafeguardGpu.AppleFamily) is { } g)
        {
            Console.WriteLine($"[Graphics] A script set Graphics.Quality to {level}; honoured, although {g.Reason}");
        }
    }

    private (int AppleFamily, GpuTier Tier) SafeguardGpu =>
        SafeguardGpuForTests ?? (Backend.Bgfx.MetalGpu.AppleFamily, BgfxUniversalBackend.TierOf(Backend.Bgfx.MetalGpu.Name));

    private ResolutionInput SafeguardInput(GraphicsSettings graphics, QualityLevel level)
    {
        var q = graphics.QualityFor(level);
        return new ResolutionInput(_fbWidth, _fbHeight, DpiScale, level, q,
            graphics.AntiAliasing is AntiAliasing.Msaa or AntiAliasing.MsaaAndFxaa,
            graphics.BloomEnabled ? q.BloomLevels : 0,
            graphics.AmbientOcclusionEnabled && q.AmbientOcclusionSamples > 0,
            SafeguardGpu.Tier, Backend.Bgfx.MetalGpu.RecommendedWorkingSetBytes,
            BgfxUniversalBackend.SettingOf(EditorGraphics.RenderResolution));
    }

    // The projects (by key) whose Classic-only notice this session has shown: once each, so reopening stays quiet.
    private readonly HashSet<string> _compatibilityNoticeShown = new(StringComparer.Ordinal);

    /// <summary>
    /// Entering a project (<paramref name="sessionKey"/>: its Id, or one key for every new world): when it asks for the
    /// Universal renderer and only Classic draws here (the macOS app), a short notice, once per project per session. The
    /// project's settings are not changed.
    /// </summary>
    internal void ShowGraphicsCompatibilityNotice(string sessionKey)
    {
        if (Capabilities.CompatibilityNotice(_graphicsState.Settings) is not { } notice || !_compatibilityNoticeShown.Add(sessionKey))
        {
            return;
        }

        Console.WriteLine($"[Graphics] {notice}");
        ShowToast(notice, 7f);
    }

    /// <summary>Back in the Hub: the project's textures and meshes are released (render targets stay for the next one).</summary>
    internal void ReleaseProjectGraphics()
    {
        ReleaseTextTextures();
        _universal?.ResetProject();
        ResetProjectAudio();
    }

    /// <summary>A Graphics panel edit (the caller records undo).</summary>
    internal void SetGraphics(GraphicsSettings settings) => _graphicsState.Set(settings);

    // The Universal renderer starts (compiles its shaders, creates its resources) the first time a project needs it, so
    // a session with only Classic projects pays nothing for it.
    private void InitializeUniversalGl() =>
        _universal = new UniversalRenderer(UniversalBackends.For(_backend, out _) ?? throw new InvalidOperationException(UniversalBackends.MetalUnavailable));

    // Configures and collects the frame for the Universal renderer (true when it draws this frame).
    private bool BeginUniversalFrame()
    {
        _universalFrame = false;
        if (_universal is null || _workspace is null || _selection is null
            || (_backend != RenderBackendKind.OpenGL && !UniversalOnMetal) || EffectiveGraphics.Renderer != RendererKind.Universal)
        {
            return false;
        }

        if (!_universal.Started)
        {
            // Metal: the sentinel says "starting" until the renderer proved healthy, so a crash during start-up makes the
            // next launch draw Classic with that reason instead of crashing again.
            _universalHealth?.MarkStarting(BuildVersion);
            if (_universal.Initialize())
            {
                Console.WriteLine($"[Graphics] Universal renderer ready: {_universal.ProgramCount} programs compiled in {_universal.ProgramMilliseconds:0} ms");
            }
            else
            {
                Console.WriteLine($"[Graphics] The Universal renderer could not start; every project draws with the Classic renderer this session ({_universal.FailureReason})");
                // A clean, caught failure (not a crash): nothing to remember for the next launch.
                _universalHealth?.Clear();
            }
        }

        if (!_universal.Healthy)
        {
            if (EffectiveGraphics.Renderer == RendererKind.Universal && !_universalFailureShown)
            {
                _universalFailureShown = true;
                ShowToast("Graphics: the Universal renderer could not start; showing the Classic renderer (see the log)", 6f);
            }

            return false;
        }

        if (!UsingUniversal)
        {
            return false;
        }

        if (UniversalOnMetal)
        {
            DecideSafeguard();
            WarnScriptQuality();
        }

        var graphics = EffectiveGraphics;
        _universal.Configure(graphics, graphics.QualityFor(EffectiveQualityLevel), EffectiveAtmosphere, ProjectRoot);
        _environmentObjects.Clear();
        foreach (var drawable in _drawables)
        {
            if (IsEnvironmentDrawn(drawable))
            {
                _environmentObjects.Add(drawable);
            }
        }
        _universal.BeginFrame(_workspace.Parts, _environmentObjects, _selection.SelectedParts, _camera.Position);
        CollectUniversalSprites();
        _universalFrame = true;
        return true;
    }

    // publishStatistics: the window's frame (not a thumbnail or capture render) — its measurements go to the overlay,
    // Lua's Graphics.Stats and the log.
    private void EndUniversalFrame(bool publishStatistics = false)
    {
        if (publishStatistics)
        {
            PublishStatistics();
        }

        if (_universalFrame)
        {
            _universal!.EndFrame();
            if (_universal.CheckRuntimeFailure())
            {
                // Fallback design F8, third failure: Classic draws from the next frame, for this session (logged by the
                // backend). It was caught, not a crash: the start is recorded as healthy, so the next launch tries again.
                _universalFailureShown = true;
                if (_universalHealth is not null && !_universalHealthRecorded)
                {
                    _universalHealthRecorded = true;
                    _universalHealth.MarkHealthy(BuildVersion);
                }

                ShowToast("Graphics: the Universal renderer ran out of GPU memory; showing the Classic renderer (see the log)", 6f);
            }
            if (_universalHealth is not null && !_universalHealthRecorded && ++_universalHealthyFrames >= UniversalHealth.HealthyFrames)
            {
                _universalHealthRecorded = true;
                _universalHealth.MarkHealthy(BuildVersion);
                Console.WriteLine($"[Graphics] Universal (Metal) healthy after {UniversalHealth.HealthyFrames} frames");
            }
        }

        _universalFrame = false;
    }

    private long _statisticsFrame;

    /// <summary>The Hub's frame: no project renderer, so the statistics say "None" (never a stale project frame).</summary>
    internal void PublishIdleStatistics()
    {
        _statisticsFrame++;
        Wisko.Engine.Graphics.RenderStatistics.Publish(new Wisko.Engine.Graphics.RenderFrameStatistics
        {
            Renderer = "None",
            Backend = _backend == RenderBackendKind.OpenGL ? "OpenGL" : "Metal",
            Frame = _statisticsFrame
        });
    }

    // The frame's measurements for the overlay (F3), Lua's Graphics.Stats and the log. Classic counts nothing (null);
    // the Hub (no project) publishes "None".
    private void PublishStatistics()
    {
        _statisticsFrame++;
        var backend = _backend == RenderBackendKind.OpenGL ? "OpenGL" : "Metal";
        if (_universalFrame && _universal is { Healthy: true } u)
        {
            var s = u.Stats;
            Wisko.Engine.Graphics.RenderStatistics.Publish(new Wisko.Engine.Graphics.RenderFrameStatistics
            {
                Renderer = "Universal",
                Backend = backend,
                Frame = _statisticsFrame,
                DrawCalls = s.DrawCalls,
                SurfaceDrawCalls = s.SurfaceDrawCalls,
                ShadowDrawCalls = s.ShadowDrawCalls,
                PostPasses = s.PostPasses,
                VisibleObjects = s.Items,
                ObjectsDrawn = s.ItemsDrawn,
                ObjectsCulled = s.ItemsCulled,
                Lights = s.Lights,
                Triangles = s.Triangles,
                ShadowMapsRendered = s.ShadowMapsRendered,
                MaterialChanges = u.Gl is null ? null : s.MaterialChanges,
                TextureBinds = u.Gl is null ? null : s.TextureBinds,
                ProgramChanges = u.Gl is null ? null : s.ProgramChanges,
                CollectMs = s.CollectMs,
                SceneCpuMs = s.SceneCpuMs,
                GpuMs = s.GpuMs,
                GpuBytes = u.GpuBytes,
                Textures = u.Textures.Count,
                Meshes = u.MeshCount,
                Programs = u.ProgramCount
            });
            return;
        }

        Wisko.Engine.Graphics.RenderStatistics.Publish(new Wisko.Engine.Graphics.RenderFrameStatistics
        {
            Renderer = _workspace is null ? "None" : "Classic",
            Backend = backend,
            Frame = _statisticsFrame
        });
    }

    private static string BuildVersion =>
        typeof(Renderer).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false) is [System.Reflection.AssemblyInformationalVersionAttribute a, ..]
            ? a.InformationalVersion
            : "unknown";

    // bgfx: the Universal renderer on Metal, when the development flag asks for it, this Mac is eligible and the last
    // start did not crash. It starts (validates and creates its shaders) the first time a project needs it.
    private void InitializeUniversalBgfx()
    {
        if (!UniversalOnMetal)
        {
            return;
        }

        var reason = ForceIneligibleForTests ? "forced ineligible (test)" : UniversalEligibility.Check(MetalFactsNow());
        if (reason is not null)
        {
            _universalMetalReason = reason;
            Console.WriteLine($"[Graphics] Universal (Metal) unavailable: eligibility: {reason}; drawing Classic");
            return;
        }

        Console.WriteLine($"[Graphics] Metal device: {Backend.Bgfx.MetalGpu.Name}, family Apple{Backend.Bgfx.MetalGpu.AppleFamily}, recommended working set {Backend.Bgfx.MetalGpu.RecommendedWorkingSetBytes >> 20} MB, macOS {Environment.OSVersion.Version}");
        if (UniversalHealthPath is { } healthPath)
        {
            _universalHealth = new UniversalHealth(healthPath);
            var previous = _universalHealth.Read();
            if (previous.State == UniversalHealthState.Starting)
            {
                _universalMetalReason = previous.LastFatal is { } fatal
                    ? $"the last session stopped with a renderer error ({fatal})"
                    : "the last session stopped while the Universal renderer was starting";
                Console.WriteLine($"[Graphics] Universal (Metal) unavailable: previous-session: {_universalMetalReason}; drawing Classic (delete {healthPath} to try again)");
                _universalHealth = null;
                return;
            }
        }

        // A bgfx fatal error while Universal runs is remembered, so the next launch draws Classic and says why.
        Backend.Bgfx.BgfxCallback.FatalObserver = text =>
        {
            if (_universal is { Started: true })
            {
                _universalHealth?.RecordFatal(BuildVersion, text);
            }
        };
        _universal = new UniversalRenderer(frame => new BgfxUniversalBackend(frame));
    }

    private static unsafe MetalFacts MetalFactsNow()
    {
        var caps = global::Bgfx.bgfx.get_caps();
        bool Has(global::Bgfx.bgfx.TextureFormat format, global::Bgfx.bgfx.CapsFormatFlags flags) =>
            (caps->formats[(int)format] & (uint)flags) == (uint)flags;
        return new MetalFacts(
            OperatingSystem.IsMacOS(),
            System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64,
            Environment.OSVersion.Version,
            Backend.Bgfx.MetalGpu.AppleFamily,
            Has(global::Bgfx.bgfx.TextureFormat.RGBA16F, global::Bgfx.bgfx.CapsFormatFlags.TextureFramebufferMsaa),
            Has(global::Bgfx.bgfx.TextureFormat.D32F, global::Bgfx.bgfx.CapsFormatFlags.TextureFramebuffer),
            Has(global::Bgfx.bgfx.TextureFormat.RGBA32F, global::Bgfx.bgfx.CapsFormatFlags.Texture2d),
            Backend.Bgfx.MetalGpu.RecommendedWorkingSetBytes,
            GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);
    }

    // The world through the Universal renderer, directly into the bound framebuffer (camera feeds, thumbnails).
    private void RenderWorldUniversalDirect(float aspect, EditorCamera camera, bool selection)
    {
        GL_Viewport(out var width, out var height);
        var view = ViewSetup.FromCamera(camera, aspect, width, height);
        _universal!.RenderDirect(view, _ => DrawUniversalParticles(camera), selection);
    }

    private static void GL_Viewport(out int width, out int height)
    {
        var viewport = new int[4];
        OpenTK.Graphics.OpenGL4.GL.GetInteger(OpenTK.Graphics.OpenGL4.GetPName.Viewport, viewport);
        width = global::System.Math.Max(1, viewport[2]);
        height = global::System.Math.Max(1, viewport[3]);
    }

    private void ShutdownUniversalGl()
    {
        ReleaseTextTextures();
        _universal?.Dispose();
        _universal = null;
    }

    private void ShutdownUniversalBgfx()
    {
        // A clean shutdown after a healthy start is a healthy start (even before 120 frames).
        if (_universalHealth is not null && _universal is { Started: true, Healthy: true } && !_universalHealthRecorded)
        {
            _universalHealth.MarkHealthy(BuildVersion);
        }

        Backend.Bgfx.BgfxCallback.FatalObserver = null;
        _universal?.Dispose();
        _universal = null;
    }
}
