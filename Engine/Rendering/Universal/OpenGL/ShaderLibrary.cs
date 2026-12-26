namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// The Universal renderer's GLSL programs: sources embedded in the engine ("Engine.Universal.*"), composed as
/// <c>#version 330 core</c> + the variant's #defines + (fragment stage) common.glsl and the shared Atmosphere
/// functions + the file. Each (vertex, fragment, defines) variant is compiled once and cached for the renderer's
/// lifetime; nothing is compiled per frame. A failure never throws: the program is null, the error is kept in
/// <see cref="Errors"/> and logged once, and the renderer falls back to the Classic renderer.
/// </summary>
internal sealed class ShaderLibrary : IDisposable
{
    private readonly Dictionary<string, GlProgram?> _programs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _sources = new(StringComparer.Ordinal);
    private readonly List<string> _errors = [];

    /// <summary>
    /// Test hook: a shader file name (e.g. "surface.frag") whose source is deliberately broken, to verify that a
    /// compile failure falls back safely. Null in normal use.
    /// </summary>
    internal static string? BreakForTests { get; set; }

    public IReadOnlyList<string> Errors => _errors;

    public int CompiledCount => _programs.Values.Count(p => p is not null);

    /// <summary>Milliseconds spent compiling and linking so far (start-up cost diagnostics).</summary>
    public double CompileMilliseconds { get; private set; }

    public GlProgram? Get(string vertex, string fragment, params string[] defines)
    {
        var key = vertex + "|" + fragment + "|" + string.Join(",", defines);
        if (_programs.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        GlProgram? program = null;
        string? error;
        try
        {
            var header = "#version 330 core\n" + string.Concat(defines.Select(d => $"#define {d}\n"));
            var vertexSource = header + "#line 1\n" + Source(vertex);
            var fragmentSource = header + Source("common.glsl") + "\n" + AtmosphereSkyRenderer.AtmosphereFunctions + "\n#line 1\n" + Source(fragment);
            program = GlProgram.TryCreate($"{vertex}+{fragment}{(defines.Length > 0 ? " [" + string.Join(", ", defines) + "]" : string.Empty)}",
                vertexSource, fragmentSource, out error);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            error = ex.Message;
        }

        CompileMilliseconds += clock.Elapsed.TotalMilliseconds;
        if (program is null)
        {
            var message = error ?? "unknown error";
            _errors.Add(message);
            Console.WriteLine($"[Graphics] Shader failed: {message.Trim()}");
        }

        _programs[key] = program;
        return program;
    }

    private string Source(string name)
    {
        if (!_sources.TryGetValue(name, out var text))
        {
            text = ExpandIncludes(Load(name), name);
            _sources[name] = text;
        }

        return string.Equals(BreakForTests, name, StringComparison.Ordinal) ? text + "\n this is not GLSL;\n" : text;
    }

    /// <summary>An embedded source by its path below Shaders/ ("surface.frag", "shared/brdf.glsl").</summary>
    internal static string Load(string name)
    {
        var resource = "Engine.Universal." + name.Replace('/', '.');
        using var stream = typeof(ShaderLibrary).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded shader source not found: {resource}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Replaces each line <c>#include "shared/&lt;file&gt;"</c>, with its line ending, by that file's text (which ends with
    /// a line ending of its own). The shared files are exact cut-outs of the 0.1.0 sources, so the composed GLSL is
    /// byte for byte what 0.1.0 compiled. Only <c>shared/</c> files can be included, and they include nothing.
    /// </summary>
    internal static string ExpandIncludes(string text, string name)
    {
        const string Directive = "#include \"";
        if (!text.Contains(Directive, StringComparison.Ordinal))
        {
            return text;
        }

        var result = new System.Text.StringBuilder(text.Length + 8192);
        var position = 0;
        while (text.IndexOf(Directive, position, StringComparison.Ordinal) is var at && at >= 0)
        {
            var close = text.IndexOf('"', at + Directive.Length);
            if ((at > 0 && text[at - 1] != '\n') || close < 0)
            {
                throw new InvalidOperationException($"{name}: an #include must start a line and name a file in quotes");
            }

            var file = text.Substring(at + Directive.Length, close - at - Directive.Length);
            if (!file.StartsWith("shared/", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{name}: only shared/ files can be included ({file})");
            }

            var shared = Load(file);
            if (shared.Contains(Directive, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{file}: shared files include nothing");
            }

            var end = close + 1;
            end += end < text.Length && text[end] == '\r' ? 1 : 0;
            end += end < text.Length && text[end] == '\n' ? 1 : 0;
            result.Append(text, position, at - position).Append(shared);
            position = end;
        }

        return result.Append(text, position, text.Length - position).ToString();
    }

    public void Dispose()
    {
        foreach (var program in _programs.Values)
        {
            program?.Dispose();
        }

        _programs.Clear();
    }
}
