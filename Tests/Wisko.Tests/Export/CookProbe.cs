using System.Diagnostics;
using Wisko.Engine.Assets;

namespace Wisko.Tests.Export;

/// <summary>
/// --cook-probe &lt;project&gt; [--out &lt;folder&gt;]: cooks every model of a project, reads each back and compares it with the
/// Assimp decode (Game Export V1 measurements: sizes, cook and load times). Writes nothing into the project.
/// </summary>
internal static class CookProbe
{
    public static int Run(string project, string outFolder)
    {
        var assets = new ModelAssetCache();
        assets.SetProject(project);
        var models = Directory.EnumerateFiles(Path.Combine(project, "Assets"), "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase)
                || f.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(project, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
        long sourceBytes = 0, cookedBytes = 0, rawBytes = 0;
        double decodeMs = 0, writeMs = 0, readMs = 0;
        var failures = 0;
        foreach (var key in models)
        {
            var watch = Stopwatch.StartNew();
            var model = assets.DecodeOriginal(key, out var error);
            decodeMs += watch.Elapsed.TotalMilliseconds;
            if (model is null)
            {
                Console.WriteLine($"[FAIL] {key}: {error}");
                failures++;
                continue;
            }

            sourceBytes += new FileInfo(Path.Combine(project, key)).Length;
            var cookedPath = CookedModelFile.PathFor(outFolder, key);
            Directory.CreateDirectory(Path.GetDirectoryName(cookedPath)!);
            watch.Restart();
            using (var file = File.Create(cookedPath))
            {
                CookedModelFile.Write(file, model, project);
            }

            writeMs += watch.Elapsed.TotalMilliseconds;
            cookedBytes += new FileInfo(cookedPath).Length;
            using (var raw = new MemoryStream())
            {
                CookedModelFile.Write(raw, model, project, compress: false);
                rawBytes += raw.Length;
            }

            watch.Restart();
            var back = CookedModelFile.ReadFile(cookedPath, project, Path.Combine(project, key));
            readMs += watch.Elapsed.TotalMilliseconds;
            if (!CookedModelFile.Equivalent(model, back, project, out var difference))
            {
                Console.WriteLine($"[FAIL] {key}: read back differs: {difference}");
                failures++;
            }
        }

        assets.Dispose();
        Console.WriteLine($"{models.Count} models, {failures} failed");
        Console.WriteLine($"source {sourceBytes / 1048576.0:0.0} MB, cooked (Deflate) {cookedBytes / 1048576.0:0.0} MB, cooked raw {rawBytes / 1048576.0:0.0} MB");
        Console.WriteLine($"Assimp decode {decodeMs:0} ms, cook write {writeMs:0} ms, cooked read {readMs:0} ms");
        return failures == 0 ? 0 : 1;
    }
}
