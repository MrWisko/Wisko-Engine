using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Universal;
using Wisko.Tests.Tools;

namespace Wisko.Tests.Checks;

/// <summary>
/// Universal Graphics M0 (toolchain and test tooling), headless on every OS:
/// <list type="bullet">
/// <item>the Metal shader list (tools/shaders/metal-shaders.txt) against the compiled binaries, the ones embedded in the
/// engine, and the lock (sources unchanged since they were compiled);</item>
/// <item>the GLSL the Universal renderer sends to the OpenGL driver, per program, against the hashes recorded from Wisko
/// 0.1.0 (the Windows renderer's input must not change unless intended);</item>
/// <item>the image comparison used for rendering parity, on synthetic images.</item>
/// </list>
/// Text files are hashed with line endings normalized to LF, so a Windows checkout (Git's autocrlf) gives the same
/// result as macOS. No GPU and no shaderc are needed.
/// </summary>
internal static class ShaderToolchainChecks
{
    private const string ShadersFolder = "Engine/Rendering/Backend/Bgfx/Shaders";
    private const string MetalList = "tools/shaders/metal-shaders.txt";
    private const string MetalLock = "tools/shaders/metal-shaders.lock";
    public const string UniversalGlslHashes = "Tests/Wisko.Tests/Golden/universal-glsl.sha256";

    /// <summary>
    /// Every program the Universal renderer compiles (vertex, fragment, defines), in UniversalRenderer.Initialize's order.
    /// 24 programs in Wisko 0.1.0.
    /// </summary>
    public static readonly (string Vertex, string Fragment, string[] Defines)[] UniversalPrograms =
    [
        ("surface.vert", "surface.frag", []),
        ("surface.vert", "surface.frag", ["SKINNED"]),
        ("surface.vert", "surface.frag", ["DIRECT_OUTPUT"]),
        ("surface.vert", "surface.frag", ["SKINNED", "DIRECT_OUTPUT"]),
        ("surface.vert", "surface.frag", ["INSTANCED"]),
        ("surface.vert", "surface.frag", ["INSTANCED", "DIRECT_OUTPUT"]),
        ("fullscreen.vert", "sky.frag", []),
        ("fullscreen.vert", "sky.frag", ["DIRECT_OUTPUT"]),
        ("outline.vert", "outline.frag", []),
        ("outline.vert", "outline.frag", ["SKINNED"]),
        ("outline.vert", "outline.frag", ["DIRECT_OUTPUT"]),
        ("outline.vert", "outline.frag", ["SKINNED", "DIRECT_OUTPUT"]),
        ("particle.vert", "particle.frag", []),
        ("particle.vert", "particle.frag", ["DIRECT_OUTPUT"]),
        ("sprite.vert", "sprite.frag", []),
        ("sprite.vert", "sprite.frag", ["DIRECT_OUTPUT"]),
        ("fullscreen.vert", "composite.frag", []),
        ("fullscreen.vert", "bloom.frag", []),
        ("fullscreen.vert", "fxaa.frag", []),
        ("fullscreen.vert", "ssao.frag", []),
        ("fullscreen.vert", "ssao_blur.frag", []),
        ("fullscreen.vert", "depth_copy.frag", []),
        ("fullscreen.vert", "env_prefilter.frag", []),
        ("fullscreen.vert", "brdf_lut.frag", []),
        ("depth.vert", "depth.frag", []),
        ("depth.vert", "depth.frag", ["SKINNED"]),
        ("depth.vert", "depth.frag", ["DISTANCE_DEPTH"]),
        ("depth.vert", "depth.frag", ["SKINNED", "DISTANCE_DEPTH"]),
        ("depth.vert", "depth.frag", ["INSTANCED"]),
        ("depth.vert", "depth.frag", ["INSTANCED", "DISTANCE_DEPTH"]),
    ];

    public static void MetalShaders(TestReport report)
    {
        var root = RepositoryRoot();
        var entries = ReadMetalList(Path.Combine(root, MetalList));
        report.Check($"the Metal shader list names shaders ({entries.Count})", entries.Count > 0);

        var compiledFolder = Path.Combine(root, ShadersFolder, "compiled", "metal");
        var onDisk = Directory.GetFiles(compiledFolder, "*.bin", SearchOption.AllDirectories)
            .Select(f => "compiled/metal/" + Path.GetRelativePath(compiledFolder, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToList();
        var listed = entries.Select(e => e.Output).ToList();
        var unlisted = onDisk.Except(listed).ToList();
        var missing = listed.Except(onDisk).ToList();
        var duplicates = listed.GroupBy(o => o).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        report.Check("every compiled Metal binary is in the list, exactly once", unlisted.Count == 0 && duplicates.Count == 0,
            unlisted.Count + duplicates.Count == 0 ? null : $"unlisted: {string.Join(", ", unlisted)}; duplicates: {string.Join(", ", duplicates)}");
        report.Check("every listed binary exists", missing.Count == 0, missing.Count == 0 ? null : string.Join(", ", missing));

        var sourcesMissing = entries.SelectMany(e => new[] { e.Source, e.VaryingDef })
            .Where(f => !File.Exists(Path.Combine(root, ShadersFolder, f))).Distinct().ToList();
        report.Check("every listed source and varying definition exists", sourcesMissing.Count == 0, string.Join(", ", sourcesMissing));
        report.Check("every list line has a stage of vertex or fragment (compute: not used yet)",
            entries.All(e => e.Stage is "vertex" or "fragment"), string.Join(", ", entries.Where(e => e.Stage is not ("vertex" or "fragment")).Select(e => e.Output)));

        // What ships: the engine embeds each binary as Engine.Bgfx.Shaders.metal.<name>.bin (universal/<name>.bin as
        // Engine.Bgfx.Shaders.metal.universal.<name>.bin), byte for byte the file on disk.
        var engine = typeof(PngEncoder).Assembly;
        var embeddedWrong = new List<string>();
        foreach (var entry in entries.Where(e => File.Exists(Path.Combine(root, ShadersFolder, e.Output))))
        {
            using var stream = engine.GetManifestResourceStream(MetalResourceName(entry.Output));
            if (stream is null)
            {
                embeddedWrong.Add(entry.Output + " (not embedded)");
                continue;
            }

            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            if (!copy.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(root, ShadersFolder, entry.Output))))
            {
                embeddedWrong.Add(entry.Output + " (embedded bytes differ from the file)");
            }
        }

        report.Check("the engine embeds exactly the listed binaries' bytes", embeddedWrong.Count == 0, string.Join("; ", embeddedWrong));
        var embeddedCount = engine.GetManifestResourceNames().Count(n => n.StartsWith("Engine.Bgfx.Shaders.metal.", StringComparison.Ordinal));
        report.Check($"no other Metal binary is embedded ({embeddedCount} embedded, {entries.Count} listed)", embeddedCount == entries.Count);

        // The lock: every input (sources, varying definitions, local includes) and output, with its SHA-256.
        var lockPath = Path.Combine(root, MetalLock);
        var locked = File.Exists(lockPath) ? ReadLock(lockPath) : [];
        report.Check("the lock file exists and lists files", locked.Count > 0, lockPath);
        var needed = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            needed.Add($"{ShadersFolder}/{entry.Source}");
            needed.Add($"{ShadersFolder}/{entry.VaryingDef}");
            needed.Add($"{ShadersFolder}/{entry.Output}");
            foreach (var include in Includes(root, $"{ShadersFolder}/{entry.Source}"))
            {
                needed.Add(include);
            }
        }

        var notLocked = needed.Where(n => !locked.ContainsKey(n)).ToList();
        report.Check($"the lock covers every input and output ({needed.Count} files)", notLocked.Count == 0, string.Join(", ", notLocked));
        var stale = new List<string>();
        foreach (var (path, hash) in locked)
        {
            var file = Path.Combine(root, path);
            if (!File.Exists(file))
            {
                stale.Add(path + " (missing)");
            }
            else if (!string.Equals(Sha256(file, normalizeText: !path.EndsWith(".bin", StringComparison.Ordinal)), hash, StringComparison.OrdinalIgnoreCase))
            {
                stale.Add(path);
            }
        }

        report.Check("every locked file still has its recorded SHA-256 (no shader edited without recompiling: tools/shaders/metal-shaders.sh compile)",
            stale.Count == 0, string.Join(", ", stale));
    }

    public static void UniversalGlsl(TestReport report)
    {
        var root = RepositoryRoot();
        var recorded = ReadLock(Path.Combine(root, UniversalGlslHashes));
        var current = ComposeUniversalHashes();
        report.Check($"the composed Universal GLSL is recorded ({recorded.Count} sources for {UniversalPrograms.Length} programs)",
            recorded.Count == UniversalPrograms.Length * 2);
        var changed = current.Where(c => !recorded.TryGetValue(c.Key, out var hash) || !string.Equals(hash, c.Value, StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Key).ToList();
        var gone = recorded.Keys.Except(current.Keys).ToList();
        report.Check("every program's vertex and fragment source, as sent to the OpenGL driver, is byte for byte the recorded one",
            changed.Count == 0 && gone.Count == 0,
            changed.Count + gone.Count == 0 ? null : $"changed: {string.Join("; ", changed)}; no longer composed: {string.Join("; ", gone)}");
        report.Check("the shader test hook is off (sources are the shipped ones)", ShaderLibrary.BreakForTests is null);
    }

    public static void ImageComparison(TestReport report, string work)
    {
        const int w = 64, h = 48;
        var gradient = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var o = (y * w + x) * 4;
                gradient[o] = (byte)(x * 4);
                gradient[o + 1] = (byte)(y * 5);
                gradient[o + 2] = 128;
                gradient[o + 3] = 255;
            }
        }

        var same = ImageComparer.Compare(gradient, (byte[])gradient.Clone(), w, h);
        report.Check("identical images: 0 differing pixels, infinite PSNR, SSIM 1",
            same.Identical && double.IsPositiveInfinity(same.Psnr) && System.Math.Abs(same.Ssim - 1) < 1e-9, same.Summary());

        var onePixel = (byte[])gradient.Clone();
        onePixel[(10 * w + 20) * 4] += 10;
        var one = ImageComparer.Compare(gradient, onePixel, w, h);
        report.Check("one pixel changed by 10 in red: 1 differing, 1 over the threshold, max 10, finite PSNR",
            one.All.DifferingPixels == 1 && one.All.PixelsOverThreshold == 1 && one.All.MaxAbs == 10 && !double.IsInfinity(one.Psnr) && one.Psnr > 40,
            one.Summary());

        var small = (byte[])gradient.Clone();
        small[(10 * w + 20) * 4 + 1] += 3;
        var under = ImageComparer.Compare(gradient, small, w, h);
        report.Check("a change of 3 counts as differing but not over the default threshold of 4",
            under.All.DifferingPixels == 1 && under.All.PixelsOverThreshold == 0);

        // Half black, half white: the edge mask covers the boundary (grown by one pixel) and nothing far from it.
        var split = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            var v = (byte)(i % w < w / 2 ? 0 : 255);
            split[i * 4] = split[i * 4 + 1] = split[i * 4 + 2] = v;
            split[i * 4 + 3] = 255;
        }

        var mask = ImageComparer.EdgeMask(split, w, h);
        var row = 20 * w;
        report.Check("the edge mask covers the boundary columns and not the flat areas",
            mask[row + w / 2 - 1] && mask[row + w / 2] && mask[row + w / 2 - 2] && !mask[row + 4] && !mask[row + w - 5]);
        var edgeChange = (byte[])split.Clone();
        edgeChange[(row + w / 2) * 4] = 200;
        var onEdge = ImageComparer.Compare(split, edgeChange, w, h);
        report.Check("a difference on a silhouette is counted inside the edge mask, not outside",
            onEdge.Edges.DifferingPixels == 1 && onEdge.OutsideEdges.DifferingPixels == 0, onEdge.Summary());

        var masked = ImageComparer.Compare(gradient, onePixel, w, h, excluded: ImageComparer.Exclusion([(18, 8, 4, 4)], w, h));
        report.Check("a difference inside an exclusion rectangle is left out, and the excluded pixels are reported",
            masked.Identical && masked.ExcludedPixels == 16 && masked.All.Pixels == w * h - 16 && double.IsPositiveInfinity(masked.Psnr)
            && System.Math.Abs(masked.Ssim - 1) < 1e-9, masked.Summary());
        var maskedElsewhere = ImageComparer.Compare(gradient, onePixel, w, h, excluded: ImageComparer.Exclusion([(0, 0, 4, 4)], w, h));
        report.Check("an exclusion rectangle elsewhere leaves the difference counted", maskedElsewhere.All.DifferingPixels == 1);

        var shifted = (byte[])gradient.Clone();
        for (var i = 0; i < w * h; i++)
        {
            shifted[i * 4 + 2] = 160; // blue +32 everywhere
        }

        var tinted = ImageComparer.Compare(gradient, shifted, w, h);
        report.Check("a uniform colour shift lowers PSNR and every pixel is over the threshold",
            tinted.All.PixelsOverThreshold == w * h && tinted.Psnr < 30 && System.Math.Abs(tinted.All.MeanAbsB - 32) < 1e-9, tinted.Summary());

        Directory.CreateDirectory(work);
        var a = Path.Combine(work, "reference.png");
        var b = Path.Combine(work, "candidate.png");
        File.WriteAllBytes(a, PngEncoder.EncodeRgba(gradient, w, h));
        File.WriteAllBytes(b, PngEncoder.EncodeRgba(onePixel, w, h));
        var (loaded, lw, lh) = ImageComparer.LoadPng(a);
        report.Check("PNG written by the engine reads back byte for byte (orientation and channels)",
            lw == w && lh == h && loaded.AsSpan().SequenceEqual(gradient));
        var output = Path.Combine(work, "out");
        var exit = ImageComparer.RunCommandLine(["--compare-images", a, b, "--out", output], "--compare-images");
        var json = File.Exists(Path.Combine(output, "comparison.jsonl")) ? File.ReadAllText(Path.Combine(output, "comparison.jsonl")) : "";
        report.Check("--compare-images writes the JSON line (invariant culture), the summary and a heat map of the same size",
            exit == 0 && json.Contains("\"differing\":1", StringComparison.Ordinal) && json.Contains("\"identical\":false", StringComparison.Ordinal)
            && !json.Contains(",5", StringComparison.Ordinal) && File.Exists(Path.Combine(output, "summary.md"))
            && File.Exists(Path.Combine(output, "candidate.diff.png")) && ImageComparer.LoadPng(Path.Combine(output, "candidate.diff.png")).Width == w,
            json.Length > 160 ? json[..160] : json);
        var sizeExit = ImageComparer.RunCommandLine(["--compare-images", a, Path.Combine(work, "nothing-here.png")], "--compare-images");
        report.Check("a missing candidate is reported (exit 3), not a crash", sizeExit == 3);
    }

    /// <summary>SHA-256 of each composed Universal GLSL source (LF line endings), keyed "vertex+fragment [defines] stage".</summary>
    public static SortedDictionary<string, string> ComposeUniversalHashes()
    {
        var library = new ShaderLibrary();
        var source = typeof(ShaderLibrary).GetMethod("Source", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingMethodException("ShaderLibrary.Source");
        string Source(string name) => (string)source.Invoke(library, [name])!;

        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (vertex, fragment, defines) in UniversalPrograms)
        {
            // The composition of ShaderLibrary.Get in Wisko 0.1.0, exactly.
            var header = "#version 330 core\n" + string.Concat(defines.Select(d => $"#define {d}\n"));
            var vertexSource = header + "#line 1\n" + Source(vertex);
            var fragmentSource = header + Source("common.glsl") + "\n" + AtmosphereSkyRenderer.AtmosphereFunctions + "\n#line 1\n" + Source(fragment);
            var key = $"{vertex}+{fragment} [{string.Join(",", defines)}]";
            hashes[key + " vertex"] = TextSha256(vertexSource);
            hashes[key + " fragment"] = TextSha256(fragmentSource);
        }

        return hashes;
    }

    /// <summary><c>--record-universal-glsl &lt;file&gt;</c>: writes the current hashes (only when a change is intended).</summary>
    public static int RecordUniversalGlsl(string file)
    {
        var lines = new List<string>
        {
            "# SHA-256 of the GLSL the Universal renderer sends to the OpenGL driver (line endings normalized to LF), per program",
            "# and stage, as ShaderLibrary composes it. First recorded from Wisko 0.1.0 (f2488258); re-recorded for Wisko 1.0.0",
            "# (M7: texture offset uUvOffset in surface.vert and depth.vert; M2/M9: the sprite programs; M8: reflection probe box projection in surface.frag; M6b: instanced depth and surface programs).",
            "# The headless check \"Shader toolchain: Universal GLSL\" compares every line. Re-record only for an intended change",
            "# (Wisko.Tests --record-universal-glsl <this file>), with the reason in the commit."
        };
        lines.AddRange(ComposeUniversalHashes().Select(h => $"{h.Value}  {h.Key}"));
        File.WriteAllLines(file, lines);
        Console.WriteLine($"Wrote {lines.Count(l => !l.StartsWith("#", StringComparison.Ordinal))} hashes to {file}");
        return 0;
    }

    private static List<(string Output, string Source, string Stage, string VaryingDef, string Defines)> ReadMetalList(string path) =>
        File.ReadAllLines(path)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(p => p.Length >= 5)
            .Select(p => (p[0], p[1], p[2], p[3], p[4]))
            .ToList();

    // "<sha256>  <path or key>" lines (shasum format); # comments.
    private static Dictionary<string, string> ReadLock(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return result;
        }

        foreach (var line in File.ReadAllLines(path))
        {
            if (line.Length < 67 || line.StartsWith('#'))
            {
                continue;
            }

            result[line[66..].TrimEnd()] = line[..64];
        }

        return result;
    }

    /// <summary>
    /// A shader file's local includes, recursively, repo-relative: each name resolved against the including file's
    /// folder, then the bgfx shader folder, then the shared Universal folder (as tools/shaders/metal-shaders.sh does).
    /// </summary>
    private static IEnumerable<string> Includes(string root, string file)
    {
        var path = Path.Combine(root, file);
        if (!File.Exists(path))
        {
            yield break;
        }

        foreach (var line in File.ReadAllLines(path))
        {
            var t = line.Trim();
            var start = t.StartsWith("#include", StringComparison.Ordinal) ? t.IndexOf('"') : -1;
            if (start < 0)
            {
                continue;
            }

            var end = t.IndexOf('"', start + 1);
            if (end <= start)
            {
                continue;
            }

            var name = t[(start + 1)..end];
            var candidates = new[]
            {
                Path.Combine(Path.GetDirectoryName(path)!, name),
                Path.Combine(root, ShadersFolder, name),
                Path.Combine(root, "Engine", "Rendering", "Universal", "Shaders", name),
                Path.Combine(root, ShadersFolder, "universal", name)
            };
            var found = candidates.FirstOrDefault(File.Exists);
            if (found is null)
            {
                yield return $"{file}: missing include {name}";
                continue;
            }

            var relative = Path.GetRelativePath(root, Path.GetFullPath(found)).Replace('\\', '/');
            yield return relative;
            foreach (var nested in Includes(root, relative))
            {
                yield return nested;
            }
        }
    }

    /// <summary>The embedded resource name of a listed binary (compiled/metal/universal/x.bin -> ...metal.universal.x.bin).</summary>
    internal static string MetalResourceName(string output) =>
        "Engine.Bgfx.Shaders.metal." + output["compiled/metal/".Length..].Replace('/', '.');

    private static string Sha256(string file, bool normalizeText)
    {
        var bytes = File.ReadAllBytes(file);
        return Convert.ToHexStringLower(SHA256.HashData(normalizeText ? WithoutCarriageReturns(bytes) : bytes));
    }

    private static string TextSha256(string text) => Convert.ToHexStringLower(SHA256.HashData(WithoutCarriageReturns(Encoding.UTF8.GetBytes(text))));

    // CR LF -> LF, byte for byte (a Windows checkout with autocrlf hashes like the LF original).
    private static byte[] WithoutCarriageReturns(byte[] bytes)
    {
        var result = new List<byte>(bytes.Length);
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\r' && i + 1 < bytes.Length && bytes[i + 1] == (byte)'\n')
            {
                continue;
            }

            result.Add(bytes[i]);
        }

        return [.. result];
    }

    /// <summary>
    /// The shared shading library (Engine/Rendering/Universal/Shaders/shared): pure functions both backends include, so
    /// they must compile under OpenGL's GLSL 330 and bgfx's shaderc alike (whose Metal path parses the bgfx macros as HLSL
    /// through glslang, then SPIRV-Cross writes MSL): no GLSL array constructors, no uniforms or samplers (bgfx needs
    /// vec4-only uniforms, declared by each backend), no texture sampling (sampler syntax differs per backend), no
    /// inverse() (missing on shaderc's Metal path), no NaN/Inf tests (Metal compiles with fast math), no includes. The
    /// OpenGL sources may include only files that exist there. atmosphere.sh (shared since 0.1.0) is the documented
    /// exception: it declares <c>uniform vec4 u_atmo[13]</c>, which both backends provide.
    /// </summary>
    public static void SharedLibraryLint(TestReport report)
    {
        var root = RepositoryRoot();
        var shaders = Path.Combine(root, "Engine", "Rendering", "Universal", "Shaders");
        var shared = Path.Combine(shaders, "shared");
        var files = Directory.Exists(shared) ? Directory.GetFiles(shared, "*.glsl").OrderBy(f => f, StringComparer.Ordinal).ToArray() : [];
        report.Check("the shared shading library exists", files.Length >= 4, $"{files.Length} files");
        var forbidden = new (string Pattern, string Why)[]
        {
            (@"\buniform\b", "a uniform"),
            (@"\bsampler\w*\b", "a sampler"),
            (@"\binverse\s*\(", "inverse()"),
            (@"\b(texture|textureLod|texelFetch|textureSize|texture2D|shadow2D)\s*\(", "texture sampling"),
            (@"\b(isnan|isinf)\s*\(", "a NaN/Inf test"),
            (@"#\s*include\b", "an include"),
            (@"\b(in|out)\s+(vec|float|int|mat)\w*\s+\w+\s*;", "a stage input or output"),
            (@"\b\w+\s*\[\s*\d*\s*\]\s*\(", "a GLSL array constructor (shaderc's Metal path parses HLSL)"),
        };
        var problems = new List<string>();
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            var code = System.Text.RegularExpressions.Regex.Replace(text, @"//[^\n]*", string.Empty);
            foreach (var (pattern, why) in forbidden)
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(code, pattern))
                {
                    problems.Add($"{Path.GetFileName(file)}: {why}");
                }
            }

            if (!text.EndsWith('\n'))
            {
                problems.Add($"{Path.GetFileName(file)}: does not end with a line ending");
            }
        }

        report.Check("shared files: pure functions and constants only (no uniforms, samplers, texture sampling, inverse(), NaN tests, includes or stage IO)",
            problems.Count == 0, string.Join("; ", problems));

        var atmosphere = File.ReadAllText(Path.Combine(root, ShadersFolder, "atmosphere.sh"));
        report.Check("atmosphere.sh, the documented exception, declares only the u_atmo uniform both backends provide",
            System.Text.RegularExpressions.Regex.Matches(atmosphere, @"^\s*uniform\b.*$", System.Text.RegularExpressions.RegexOptions.Multiline)
                .Select(m => m.Value.Trim()).SequenceEqual(["uniform vec4 u_atmo[13];"]));

        var includes = Directory.GetFiles(shaders).SelectMany(f => File.ReadAllLines(f).Where(l => l.StartsWith("#include", StringComparison.Ordinal))
            .Select(l => (File: Path.GetFileName(f), Line: l))).ToList();
        var missing = includes.Where(i => !(i.Line.StartsWith("#include \"shared/", StringComparison.Ordinal) && i.Line.EndsWith('"')
            && File.Exists(Path.Combine(shaders, i.Line["#include \"".Length..^1])))).ToList();
        report.Check("the OpenGL sources include only existing shared files, one directive per line",
            includes.Count >= 4 && missing.Count == 0, $"{includes.Count} includes; bad: {string.Join(", ", missing.Select(m => m.File + ": " + m.Line))}");

        // Expansion keeps every byte, CRLF checkouts included (Git autocrlf on Windows).
        var color = ShaderLibrary.Load("shared/color.glsl");
        var crlf = "a\r\n#include \"shared/color.glsl\"\r\nb\r\n";
        var lf = "a\n#include \"shared/color.glsl\"\nb";
        report.Check("#include expansion replaces the directive and its line ending by the file, nothing else (LF and CRLF)",
            ShaderLibrary.ExpandIncludes(crlf, "test") == "a\r\n" + color + "b\r\n" && ShaderLibrary.ExpandIncludes(lf, "test") == "a\n" + color + "b"
            && ShaderLibrary.ExpandIncludes("no directives", "test") == "no directives");
        var refused = 0;
        foreach (var bad in new[] { "x #include \"shared/color.glsl\"\n", "#include \"common.glsl\"\n", "#include \"shared/none.glsl\"\n" })
        {
            try
            {
                ShaderLibrary.ExpandIncludes(bad, "test");
            }
            catch (InvalidOperationException)
            {
                refused++;
            }
        }

        report.Check("#include expansion refuses a directive mid-line, a non-shared file and a missing file", refused == 3, $"{refused}/3 refused");
    }

    internal static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Wisko.sln")))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("the repository (Wisko.sln) was not found above the test binaries");
    }
}
