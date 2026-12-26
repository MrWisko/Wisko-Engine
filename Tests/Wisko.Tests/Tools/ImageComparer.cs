using System.Globalization;
using System.Text;
using StbImageSharp;
using Wisko.Engine.Rendering;

namespace Wisko.Tests.Tools;

/// <summary>Differences of one image region (all pixels, outside or inside the edge mask).</summary>
internal sealed record RegionDifference(
    long Pixels,
    long DifferingPixels,
    long PixelsOverThreshold,
    double MeanAbsR,
    double MeanAbsG,
    double MeanAbsB,
    int MaxAbs)
{
    public double MeanAbs => (MeanAbsR + MeanAbsG + MeanAbsB) / 3.0;

    public double PercentOverThreshold => Pixels == 0 ? 0 : 100.0 * PixelsOverThreshold / Pixels;
}

/// <summary>The comparison of a candidate image with its reference (same size, RGBA, rows top-down).</summary>
internal sealed record ImageDifference(
    int Width,
    int Height,
    int Threshold,
    RegionDifference All,
    RegionDifference OutsideEdges,
    RegionDifference Edges,
    double Psnr,
    double Ssim,
    double PsnrOutsideEdges = double.PositiveInfinity)
{
    /// <summary>Pixels left out by exclusion rectangles (0 when none were given).</summary>
    public long ExcludedPixels => (long)Width * Height - All.Pixels;

    public bool Identical => All.DifferingPixels == 0;

    /// <summary>One JSON object, invariant culture; an infinite PSNR (identical images) is written as null.</summary>
    public string ToJson(string reference, string candidate)
    {
        static string Region(RegionDifference r) => string.Create(CultureInfo.InvariantCulture,
            $"{{\"pixels\":{r.Pixels},\"differing\":{r.DifferingPixels},\"over_threshold\":{r.PixelsOverThreshold},\"percent_over_threshold\":{r.PercentOverThreshold:0.####},\"mean_abs\":{r.MeanAbs:0.####},\"mean_abs_rgb\":[{r.MeanAbsR:0.####},{r.MeanAbsG:0.####},{r.MeanAbsB:0.####}],\"max_abs\":{r.MaxAbs}}}");

        var psnr = double.IsPositiveInfinity(Psnr) ? "null" : Psnr.ToString("0.###", CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture,
            $"{{\"reference\":{Quote(reference)},\"candidate\":{Quote(candidate)},\"width\":{Width},\"height\":{Height},\"threshold\":{Threshold},\"excluded_pixels\":{ExcludedPixels},\"identical\":{(Identical ? "true" : "false")},\"psnr_db\":{psnr},\"psnr_outside_edges_db\":{(double.IsPositiveInfinity(PsnrOutsideEdges) ? "null" : PsnrOutsideEdges.ToString("0.###", CultureInfo.InvariantCulture))},\"ssim\":{Ssim:0.######},\"all\":{Region(All)},\"outside_edges\":{Region(OutsideEdges)},\"edges\":{Region(Edges)}}}");
    }

    public string Summary() => string.Create(CultureInfo.InvariantCulture,
        $"{Width}x{Height}{(ExcludedPixels > 0 ? $" ({ExcludedPixels} px excluded)" : "")}: {(Identical ? "identical" : $"{All.DifferingPixels} differing pixels")}, PSNR {(double.IsPositiveInfinity(Psnr) ? "inf" : Psnr.ToString("0.00", CultureInfo.InvariantCulture))} dB, SSIM {Ssim:0.0000}, "
        + $"outside edges: mean {OutsideEdges.MeanAbs:0.000}/255, {OutsideEdges.PercentOverThreshold:0.000}% over {Threshold}, max {OutsideEdges.MaxAbs}; edges: max {Edges.MaxAbs}");

    private static string Quote(string s)
    {
        var b = new StringBuilder("\"");
        foreach (var c in s)
        {
            b.Append(c switch { '"' => "\\\"", '\\' => "\\\\", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t", _ => c < ' ' ? $"\\u{(int)c:x4}" : c.ToString() });
        }

        return b.Append('"').ToString();
    }
}

/// <summary>
/// Image comparison for rendering parity (Universal on Metal vs the OpenGL references, and a build against the previous
/// one): per-channel absolute differences, the share of pixels over a threshold, PSNR, SSIM on luminance (8x8 windows,
/// step 4), and the same numbers outside and inside an edge mask (Sobel on the reference, dilated by one pixel), so
/// multisampling differences on silhouettes can be judged apart from shading. Also a heat map. Pure CPU; no GPU.
/// </summary>
internal static class ImageComparer
{
    /// <summary>Default per-channel difference (of 255) above which a pixel counts as "over threshold".</summary>
    public const int DefaultThreshold = 4;

    /// <summary>Sobel gradient magnitude (luminance, 0-255 scale) above which a reference pixel is an edge.</summary>
    public const double EdgeGradient = 48;

    public static (byte[] Rgba, int Width, int Height) LoadPng(string path)
    {
        var image = ImageResult.FromMemory(File.ReadAllBytes(path), ColorComponents.RedGreenBlueAlpha);
        return (image.Data, image.Width, image.Height);
    }

    public static ImageDifference Compare(byte[] reference, byte[] candidate, int width, int height, int threshold = DefaultThreshold,
        bool[]? excluded = null)
    {
        if (reference.Length != width * height * 4 || candidate.Length != width * height * 4)
        {
            throw new ArgumentException("both images must be width x height RGBA");
        }

        if (excluded is not null && excluded.Length != width * height)
        {
            throw new ArgumentException("the exclusion mask must have one entry per pixel");
        }

        var edges = EdgeMask(reference, width, height);
        var all = new Accumulator();
        var outside = new Accumulator();
        var inside = new Accumulator();
        double squared = 0, squaredOutside = 0;
        long counted = 0, countedOutside = 0;
        for (var i = 0; i < width * height; i++)
        {
            if (excluded is not null && excluded[i])
            {
                continue; // a stated exclusion (e.g. a clock in the editor's Output bar), reported with the result
            }

            counted++;
            var o = i * 4;
            int dr = System.Math.Abs(reference[o] - candidate[o]);
            int dg = System.Math.Abs(reference[o + 1] - candidate[o + 1]);
            int db = System.Math.Abs(reference[o + 2] - candidate[o + 2]);
            squared += dr * dr + dg * dg + db * db;
            if (!edges[i])
            {
                squaredOutside += dr * dr + dg * dg + db * db;
                countedOutside++;
            }

            all.Add(dr, dg, db, threshold);
            (edges[i] ? inside : outside).Add(dr, dg, db, threshold);
        }

        var mse = counted == 0 ? 0 : squared / (3.0 * counted);
        var psnr = mse == 0 ? double.PositiveInfinity : 10.0 * System.Math.Log10(255.0 * 255.0 / mse);
        var mseOutside = countedOutside == 0 ? 0 : squaredOutside / (3.0 * countedOutside);
        var psnrOutside = mseOutside == 0 ? double.PositiveInfinity : 10.0 * System.Math.Log10(255.0 * 255.0 / mseOutside);
        return new ImageDifference(width, height, threshold, all.Result(), outside.Result(), inside.Result(), psnr,
            Ssim(reference, candidate, width, height, excluded), psnrOutside);
    }

    /// <summary>Reference pixels on an edge (Sobel on luminance over <see cref="EdgeGradient"/>), grown by one pixel.</summary>
    public static bool[] EdgeMask(byte[] rgba, int width, int height)
    {
        var luma = Luma(rgba, width, height);
        var raw = new bool[width * height];
        for (var y = 1; y < height - 1; y++)
        {
            for (var x = 1; x < width - 1; x++)
            {
                double L(int dx, int dy) => luma[(y + dy) * width + x + dx];
                var gx = -L(-1, -1) - 2 * L(-1, 0) - L(-1, 1) + L(1, -1) + 2 * L(1, 0) + L(1, 1);
                var gy = -L(-1, -1) - 2 * L(0, -1) - L(1, -1) + L(-1, 1) + 2 * L(0, 1) + L(1, 1);
                raw[y * width + x] = System.Math.Sqrt(gx * gx + gy * gy) > EdgeGradient;
            }
        }

        var grown = new bool[raw.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                for (var dy = -1; dy <= 1 && !grown[y * width + x]; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx >= 0 && ny >= 0 && nx < width && ny < height && raw[ny * width + nx])
                        {
                            grown[y * width + x] = true;
                            break;
                        }
                    }
                }
            }
        }

        return grown;
    }

    /// <summary>Mean SSIM of the luminance over 8x8 windows (step 4), skipping windows that touch excluded pixels; 1 for identical images.</summary>
    public static double Ssim(byte[] a, byte[] b, int width, int height, bool[]? excluded = null)
    {
        const int window = 8, step = 4;
        const double c1 = (0.01 * 255) * (0.01 * 255), c2 = (0.03 * 255) * (0.03 * 255);
        if (width < window || height < window)
        {
            return a.AsSpan().SequenceEqual(b) ? 1.0 : 0.0;
        }

        var la = Luma(a, width, height);
        var lb = Luma(b, width, height);
        double sum = 0;
        var count = 0;
        for (var y = 0; y + window <= height; y += step)
        {
            for (var x = 0; x + window <= width; x += step)
            {
                if (excluded is not null && Touches(excluded, width, x, y, window))
                {
                    continue;
                }

                double ma = 0, mb = 0;
                for (var j = 0; j < window; j++)
                {
                    for (var i = 0; i < window; i++)
                    {
                        ma += la[(y + j) * width + x + i];
                        mb += lb[(y + j) * width + x + i];
                    }
                }

                const double n = window * window;
                ma /= n;
                mb /= n;
                double va = 0, vb = 0, cov = 0;
                for (var j = 0; j < window; j++)
                {
                    for (var i = 0; i < window; i++)
                    {
                        var da = la[(y + j) * width + x + i] - ma;
                        var db = lb[(y + j) * width + x + i] - mb;
                        va += da * da;
                        vb += db * db;
                        cov += da * db;
                    }
                }

                va /= n - 1;
                vb /= n - 1;
                cov /= n - 1;
                sum += (2 * ma * mb + c1) * (2 * cov + c2) / ((ma * ma + mb * mb + c1) * (va + vb + c2));
                count++;
            }
        }

        return count == 0 ? 1.0 : sum / count;
    }

    private static bool Touches(bool[] excluded, int width, int x, int y, int window)
    {
        for (var j = 0; j < window; j++)
        {
            for (var i = 0; i < window; i++)
            {
                if (excluded[(y + j) * width + x + i])
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>A heat map: the reference in dark grey, differing pixels in red (brighter = larger; x8, clamped).</summary>
    public static byte[] HeatMap(byte[] reference, byte[] candidate, int width, int height)
    {
        var map = new byte[width * height * 4];
        var luma = Luma(reference, width, height);
        for (var i = 0; i < width * height; i++)
        {
            var o = i * 4;
            var d = System.Math.Max(System.Math.Abs(reference[o] - candidate[o]),
                System.Math.Max(System.Math.Abs(reference[o + 1] - candidate[o + 1]), System.Math.Abs(reference[o + 2] - candidate[o + 2])));
            var grey = (byte)(luma[i] * 0.3);
            map[o] = d == 0 ? grey : (byte)System.Math.Min(255, 64 + d * 8);
            map[o + 1] = d == 0 ? grey : (byte)(grey / 2);
            map[o + 2] = d == 0 ? grey : (byte)(grey / 2);
            map[o + 3] = 255;
        }

        return map;
    }

    /// <summary>
    /// <c>--compare-images &lt;reference.png&gt; &lt;candidate.png&gt; [--out &lt;folder&gt;] [--threshold n] [--mask x,y,w,h]...</c> and
    /// <c>--compare-folders &lt;reference folder&gt; &lt;candidate folder&gt; --out &lt;folder&gt;</c> (PNG files matched by name).
    /// Prints one summary line per pair; with --out also a JSON line per pair (comparison.jsonl), heat maps and
    /// summary.md. Exit 0 when every pair was compared, 3 when a file is missing or sizes differ, 2 on bad arguments.
    /// The numbers are data: gates and thresholds are decided by whoever reads them.
    /// </summary>
    public static int RunCommandLine(string[] args, string mode)
    {
        var index = Array.IndexOf(args, mode);
        if (index < 0 || index + 2 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal)
            || args[index + 2].StartsWith("--", StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"{mode} needs two paths: {mode} <reference> <candidate> [--out <folder>] [--threshold n]");
            return 2;
        }

        var reference = args[index + 1];
        var candidate = args[index + 2];
        var outIndex = Array.IndexOf(args, "--out");
        var output = outIndex >= 0 && outIndex + 1 < args.Length ? args[outIndex + 1] : null;
        var thresholdIndex = Array.IndexOf(args, "--threshold");
        var threshold = DefaultThreshold;
        if (thresholdIndex >= 0 && (thresholdIndex + 1 >= args.Length
            || !int.TryParse(args[thresholdIndex + 1], NumberStyles.None, CultureInfo.InvariantCulture, out threshold) || threshold > 255))
        {
            Console.Error.WriteLine("--threshold needs a whole number 0-255");
            return 2;
        }

        // --mask x,y,w,h (pixels, top-left origin; repeatable): left out of every comparison and reported as excluded.
        var masks = new List<(int X, int Y, int W, int H)>();
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] != "--mask")
            {
                continue;
            }

            var parts = args[i + 1].Split(',');
            if (parts.Length != 4 || !parts.All(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                Console.Error.WriteLine("--mask needs x,y,width,height in pixels (top-left origin), e.g. --mask 0,1390,2560,50");
                return 2;
            }

            var v = parts.Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            masks.Add((v[0], v[1], v[2], v[3]));
        }

        var pairs = new List<(string Name, string Reference, string Candidate)>();
        if (mode == "--compare-folders")
        {
            if (output is null)
            {
                Console.Error.WriteLine("--compare-folders needs --out <folder>");
                return 2;
            }

            foreach (var file in Directory.GetFiles(reference, "*.png").Order(StringComparer.Ordinal))
            {
                pairs.Add((Path.GetFileNameWithoutExtension(file), file, Path.Combine(candidate, Path.GetFileName(file))));
            }
        }
        else
        {
            pairs.Add((Path.GetFileNameWithoutExtension(candidate), reference, candidate));
        }

        if (output is not null)
        {
            Directory.CreateDirectory(output);
        }

        var status = 0;
        var jsonLines = new List<string>();
        var table = new List<string>
        {
            "| Image | Result | PSNR dB | PSNR outside edges dB | SSIM | Mean abs outside edges | % over threshold outside edges | Max abs |",
            "|---|---|---|---|---|---|---|---|"
        };
        foreach (var (name, refPath, candPath) in pairs)
        {
            if (!File.Exists(refPath) || !File.Exists(candPath))
            {
                Console.WriteLine($"{name}: MISSING ({(!File.Exists(refPath) ? refPath : candPath)})");
                table.Add($"| {name} | missing | | | | | |");
                status = 3;
                continue;
            }

            var (a, aw, ah) = LoadPng(refPath);
            var (b, bw, bh) = LoadPng(candPath);
            if (aw != bw || ah != bh)
            {
                Console.WriteLine($"{name}: SIZE DIFFERS ({aw}x{ah} vs {bw}x{bh})");
                table.Add($"| {name} | size differs ({aw}x{ah} vs {bw}x{bh}) | | | | | |");
                status = 3;
                continue;
            }

            var difference = Compare(a, b, aw, ah, threshold, Exclusion(masks, aw, ah));
            Console.WriteLine($"{name}: {difference.Summary()}");
            jsonLines.Add(difference.ToJson(refPath, candPath));
            var inv = CultureInfo.InvariantCulture;
            table.Add(string.Create(inv,
                $"| {name} | {(difference.Identical ? "identical" : $"{difference.All.DifferingPixels} px differ")} | {(double.IsPositiveInfinity(difference.Psnr) ? "inf" : difference.Psnr.ToString("0.00", inv))} | {(double.IsPositiveInfinity(difference.PsnrOutsideEdges) ? "inf" : difference.PsnrOutsideEdges.ToString("0.00", inv))} | {difference.Ssim:0.0000} | {difference.OutsideEdges.MeanAbs:0.000} | {difference.OutsideEdges.PercentOverThreshold:0.000} | {difference.All.MaxAbs} |"));
            if (output is not null && !difference.Identical)
            {
                File.WriteAllBytes(Path.Combine(output, name + ".diff.png"), PngEncoder.EncodeRgba(HeatMap(a, b, aw, ah), aw, ah));
            }
        }

        if (output is not null)
        {
            File.WriteAllLines(Path.Combine(output, "comparison.jsonl"), jsonLines);
            var maskText = masks.Count == 0 ? "none" : string.Join("; ", masks.Select(m => $"{m.X},{m.Y} {m.W}x{m.H}"));
            File.WriteAllLines(Path.Combine(output, "summary.md"),
                [$"# Image comparison (threshold {threshold}/255)", "", $"Reference: `{reference}`", $"Candidate: `{candidate}`",
                    $"Excluded rectangles (pixels, top-left origin): {maskText}", "", .. table]);
        }

        return status;
    }

    /// <summary>Pixels inside any of the rectangles (clipped to the image); null when there are none.</summary>
    public static bool[]? Exclusion(IReadOnlyList<(int X, int Y, int W, int H)> rectangles, int width, int height)
    {
        if (rectangles.Count == 0)
        {
            return null;
        }

        var mask = new bool[width * height];
        foreach (var (x, y, w, h) in rectangles)
        {
            for (var row = System.Math.Max(0, y); row < System.Math.Min(height, y + h); row++)
            {
                for (var column = System.Math.Max(0, x); column < System.Math.Min(width, x + w); column++)
                {
                    mask[row * width + column] = true;
                }
            }
        }

        return mask;
    }

    private static double[] Luma(byte[] rgba, int width, int height)
    {
        var luma = new double[width * height];
        for (var i = 0; i < luma.Length; i++)
        {
            luma[i] = 0.2126 * rgba[i * 4] + 0.7152 * rgba[i * 4 + 1] + 0.0722 * rgba[i * 4 + 2];
        }

        return luma;
    }

    private sealed class Accumulator
    {
        private long _pixels, _differing, _over, _sumR, _sumG, _sumB;
        private int _max;

        public void Add(int dr, int dg, int db, int threshold)
        {
            _pixels++;
            _sumR += dr;
            _sumG += dg;
            _sumB += db;
            var m = System.Math.Max(dr, System.Math.Max(dg, db));
            if (m > 0)
            {
                _differing++;
            }

            if (m > threshold)
            {
                _over++;
            }

            _max = System.Math.Max(_max, m);
        }

        public RegionDifference Result() => _pixels == 0
            ? new RegionDifference(0, 0, 0, 0, 0, 0, 0)
            : new RegionDifference(_pixels, _differing, _over, _sumR / (double)_pixels, _sumG / (double)_pixels, _sumB / (double)_pixels, _max);
    }
}
