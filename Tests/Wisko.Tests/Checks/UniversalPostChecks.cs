using System.Globalization;
using System.Text.RegularExpressions;
using Wisko.Engine.Editor;
using Wisko.Engine.Graphics;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Universal;
using Wisko.Engine.UI;

namespace Wisko.Tests.Checks;

/// <summary>
/// Universal Graphics M6, headless on every OS: the "3D Resolution" preference (file, panel row), the GPU class from
/// the Metal device name, the runtime resolution cap after an allocation failure (F8), the quality safeguard table,
/// and the Metal post-processing shaders' constants against OpenGL's.
/// </summary>
internal static class UniversalPostChecks
{
    public static void Preferences(TestReport report, string work)
    {
        Directory.CreateDirectory(work);
        var path = Path.Combine(work, EditorGraphicsPreferences.FileName);
        var saved = new EditorGraphicsPreferences { ViewportQuality = ViewportQuality.High, RenderResolution = RenderResolutionPreference.Percent63 }
            .WithViewChosen("project-a").WithViewChosen("project-b").WithViewChosen("project-a");
        var ok = saved.TrySave(path, out var error);
        var loaded = EditorGraphicsPreferences.Load(path);
        report.Check("Editor preferences: 3D Resolution and the projects whose 3D View was chosen round-trip; an Id is kept once",
            ok && loaded.ViewportQuality == ViewportQuality.High && loaded.RenderResolution == RenderResolutionPreference.Percent63
            && loaded.ViewChosenProjects.SequenceEqual(["project-a", "project-b"]),
            error ?? $"{loaded.RenderResolution} [{string.Join(",", loaded.ViewChosenProjects)}]");

        // 0.1.0 wrote only ViewportQuality; it reads only ViewportQuality from the new file (the fields are additive).
        File.WriteAllText(path, "{\n  \"FormatVersion\": 1,\n  \"ViewportQuality\": \"Low\"\n}\n");
        var old = EditorGraphicsPreferences.Load(path);
        var text = File.ReadAllText(Path.Combine(work, EditorGraphicsPreferences.FileName));
        saved.TrySave(path, out _);
        var newText = File.ReadAllText(path);
        report.Check("Editor preferences: a 0.1.0 file loads with Auto and no chosen projects; the new file keeps FormatVersion 1 and ViewportQuality",
            old is { ViewportQuality: ViewportQuality.Low, RenderResolution: RenderResolutionPreference.Auto } && old.ViewChosenProjects.Count == 0
            && newText.Contains("\"FormatVersion\": 1", StringComparison.Ordinal) && newText.Contains("\"ViewportQuality\": \"High\"", StringComparison.Ordinal)
            && text.Length > 0);

        File.WriteAllText(path, "{ \"ViewportQuality\": \"Medium\", \"RenderResolution\": \"Sideways\", \"ViewChosenProjects\": [1, \"x\", \"\", null, \"x\"] }");
        var odd = EditorGraphicsPreferences.Load(path);
        File.WriteAllText(path, "{ \"ViewChosenProjects\": \"not a list\" }");
        var notList = EditorGraphicsPreferences.Load(path);
        report.Check("Editor preferences: an unknown 3D Resolution is Auto; non-text, empty and repeated project Ids are dropped (never throws)",
            odd is { ViewportQuality: ViewportQuality.Medium, RenderResolution: RenderResolutionPreference.Auto } && odd.ViewChosenProjects.SequenceEqual(["x"])
            && notList.ViewChosenProjects.Count == 0);
    }

    public static void Panel(TestReport report)
    {
        List<SheetRow> Rendering(RendererCapabilities capabilities, RenderingNotes? notes = null) =>
            EnvironmentSheet.Rows(EnvironmentTab.Rendering, Engine.Atmosphere.AtmosphereSettings.Default, GraphicsSettings.Default,
                EditorGraphicsPreferences.Default with { RenderResolution = RenderResolutionPreference.Percent75 }, capabilities, null, false, notes);
        var metal = Rendering(RendererCapabilities.MetalUniversal, new RenderingNotes("Auto: 75% (1920x1080 of 2560x1440)", "3D View: High instead of Ultra on this Mac"));
        var row = metal.FirstOrDefault(r => r.Key == "e.resolution");
        report.Check("Rendering tab: Universal on Metal shows the 3D Resolution row (Auto, Native, 88-50%) with the live resolution and the safeguard note",
            row is not null && row.Selected == (int)RenderResolutionPreference.Percent75 && row.Options.Count == 6
            && metal.Any(r => r.Label.Contains("Auto: 75% (1920x1080 of 2560x1440)", StringComparison.Ordinal))
            && metal.Any(r => r.Label.Contains("High instead of Ultra", StringComparison.Ordinal)));
        report.Check("Rendering tab: OpenGL, Classic on Metal and a failed Metal start have no 3D Resolution row",
            new[] { RendererCapabilities.Full, RendererCapabilities.MetalClassic, RendererCapabilities.MetalUniversalUnavailable("x") }
                .All(c => Rendering(c).All(r => r.Key != "e.resolution")));
        var next = RenderingSheet.ClickPreference(EditorGraphicsPreferences.Default, "e.resolution", SheetHitPart.Next, -1);
        var back = RenderingSheet.ClickPreference(EditorGraphicsPreferences.Default, "e.resolution", SheetHitPart.Previous, -1);
        var pick = RenderingSheet.ClickPreference(EditorGraphicsPreferences.Default, "e.resolution", SheetHitPart.Option, 5);
        report.Check("Rendering tab: the 3D Resolution choice steps and picks (Auto -> Native, Auto <- 50%, pick 50%); the 3D View preference is untouched",
            next.RenderResolution == RenderResolutionPreference.Native && back.RenderResolution == RenderResolutionPreference.Percent50
            && pick.RenderResolution == RenderResolutionPreference.Percent50 && pick.ViewportQuality == ViewportQuality.Project);
    }

    public static void Policy(TestReport report)
    {
        (string Name, GpuTier Tier)[] names =
        [
            ("Apple M1", GpuTier.Base), ("Apple M1 Pro", GpuTier.Pro), ("Apple M1 Max", GpuTier.Max), ("Apple M1 Ultra", GpuTier.Max),
            ("Apple M2", GpuTier.Base), ("Apple M3 Pro", GpuTier.Pro), ("Apple M4 Max", GpuTier.Max), ("Apple M5", GpuTier.Base), ("Apple M5 Pro", GpuTier.Pro)
        ];
        report.Check("GPU class from the Metal device name (M1-M5 base, Pro, Max and Ultra)", names.All(n => BgfxUniversalBackend.TierOf(n.Name) == n.Tier),
            string.Join(", ", names.Where(n => BgfxUniversalBackend.TierOf(n.Name) != n.Tier).Select(n => n.Name)));
        report.Check("3D Resolution preference -> policy setting (Auto, Native, fixed 88/75/63/50%)",
            BgfxUniversalBackend.SettingOf(RenderResolutionPreference.Auto) == RenderResolutionSetting.Auto
            && BgfxUniversalBackend.SettingOf(RenderResolutionPreference.Native) == RenderResolutionSetting.Native
            && BgfxUniversalBackend.SettingOf(RenderResolutionPreference.Percent88) == RenderResolutionSetting.Fixed(88)
            && BgfxUniversalBackend.SettingOf(RenderResolutionPreference.Percent50) == RenderResolutionSetting.Fixed(50));

        // F8: after a target allocation failure the step is capped one ladder step lower, with the reason named.
        var input = new ResolutionInput(2560, 1440, 2f, QualityLevel.High, QualitySettings.High, true, 5, true, GpuTier.Pro, 18L << 30, RenderResolutionSetting.Auto);
        var full = ResolutionPolicy.Choose(input);
        var capped = ResolutionPolicy.Capped(input, full, ResolutionPolicy.StepBelow(full.Step));
        var custom = input with { Settings = QualitySettings.High with { RenderScale = 0.5f } };
        var cappedCustom = ResolutionPolicy.Capped(custom, ResolutionPolicy.Choose(custom), 0.75f);
        report.Check("F8: the 3D resolution is capped one ladder step down after a failure (100% -> 87.5%), named in the reason; the Custom scale still multiplies",
            full.Step == 1f && capped is { Step: 0.875f, Width: 2240, Height: 1260 } && capped.Reason.Contains("after a GPU memory failure", StringComparison.Ordinal)
            && cappedCustom is { Step: 0.75f, Width: 960, Height: 540 }
            && ResolutionPolicy.StepBelow(0.875f) == 0.75f && ResolutionPolicy.StepBelow(0.5f) == 0.5f
            && ResolutionPolicy.Capped(input, capped, 1f) == capped,
            $"{capped.Width}x{capped.Height} {capped.Reason}; custom {cappedCustom.Width}x{cappedCustom.Height}");
    }

    public static void Safeguard(TestReport report)
    {
        Func<QualityLevel, ResolutionInput> Display(int width, int height, float dpi, GpuTier tier) => level =>
        {
            var q = GraphicsSettings.Default.QualityFor(level);
            return new ResolutionInput(width, height, dpi, level, q, true, q.BloomLevels, q.AmbientOcclusionSamples > 0, tier, 5_400_000_000L, RenderResolutionSetting.Auto);
        };

        // The documented example (doc 05): Ultra on an M1 with a 2880x1800 framebuffer -> High.
        var m1 = Display(2880, 1800, 2f, GpuTier.Base);
        var ultraM1 = QualitySafeguard.Check(QualityLevel.Ultra, m1, 7);
        report.Check("Safeguard: Ultra on an M1 (2880x1800) previews at High, with the estimate and its budget in the reason",
            ultraM1 is { Level: QualityLevel.High, ProjectLevel: QualityLevel.Ultra } && ultraM1.Value.Reason.Contains("not a target", StringComparison.Ordinal),
            ultraM1?.Reason);
        report.Check("Safeguard: Medium and High on that M1 are kept (estimates within the 60 Hz budgets)",
            QualitySafeguard.Check(QualityLevel.Medium, m1, 7) is null && QualitySafeguard.Check(QualityLevel.High, m1, 7) is null);

        // The measured Mac: nothing is reduced on the M5 Pro, at 2560x1440 or full screen on its 3024x1964 display.
        var m5 = Display(2560, 1440, 2f, GpuTier.Pro);
        var m5Full = Display(3024, 1964, 2f, GpuTier.Pro);
        var levels = new[] { QualityLevel.Medium, QualityLevel.High, QualityLevel.Ultra };
        report.Check("Safeguard: the M5 Pro (measured) keeps every level at 2560x1440 and 3024x1964",
            levels.All(l => QualitySafeguard.Check(l, m5, 10) is null && QualitySafeguard.Check(l, m5Full, 10) is null));
        report.Check("Safeguard: Low and Custom are never reduced (Custom values are the person's own choice)",
            QualitySafeguard.Check(QualityLevel.Low, m1, 7) is null && QualitySafeguard.Check(QualityLevel.Custom, m1, 7) is null);

        // An M1 Pro on a 6K display at 1x: Ultra goes down; the order is the resolution first (Auto at each level), then the level.
        var sixK = Display(6016, 3384, 1f, GpuTier.Pro);
        var ultra6K = QualitySafeguard.Check(QualityLevel.Ultra, sixK, 7);
        var estimate = QualitySafeguard.EstimateMs(QualityLevel.Ultra, 2560, 1440, 10, GpuTier.Pro);
        report.Check("Safeguard: an M1 Pro on a 6K display at 1x previews Ultra lower (reason in invariant numbers); the M5 Pro estimate equals the measurement it comes from (9.25 ms at 2560x1440)",
            ultra6K is { Level: < QualityLevel.Ultra } && ultra6K.Value.Reason.Contains("(budget 16.6 ms)", StringComparison.Ordinal) && MathF.Abs(estimate - 9.25f) < 0.05f,
            string.Create(CultureInfo.InvariantCulture, $"{ultra6K?.Level} ({ultra6K?.Reason}); estimate {estimate:0.00} ms"));
    }

    public static void ShaderText(TestReport report)
    {
        var root = ShaderToolchainChecks.RepositoryRoot();
        static HashSet<string> Numbers(string text) =>
            [.. Regex.Matches(Regex.Replace(text, @"//[^\n]*", string.Empty), @"(?<![\w.])\d+\.\d+(e-?\d+)?").Select(m => m.Value.TrimEnd('0').TrimEnd('.'))];
        foreach (var (gl, metal) in new[] { ("bloom.frag", "fs_u_bloom.sc"), ("ssao.frag", "fs_u_ssao.sc"), ("ssao_blur.frag", "fs_u_ssao_blur.sc"), ("fxaa.frag", "fs_u_fxaa.sc") })
        {
            var glNumbers = Numbers(File.ReadAllText(Path.Combine(root, "Engine", "Rendering", "Universal", "Shaders", gl)));
            var metalNumbers = Numbers(File.ReadAllText(Path.Combine(root, "Engine", "Rendering", "Backend", "Bgfx", "Shaders", "universal", metal)));
            var missing = glNumbers.Except(metalNumbers).ToList();
            report.Check($"Metal {metal} has every constant of OpenGL's {gl} (weights, thresholds, noise)", missing.Count == 0 && glNumbers.Count > 0,
                missing.Count == 0 ? $"{glNumbers.Count} constants" : "missing " + string.Join(", ", missing));
        }
    }
}
