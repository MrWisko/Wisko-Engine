using System.Globalization;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;

namespace Wisko.Engine.UI;

/// <summary>
/// The render statistics overlay (F3, or Project ▸ Render Statistics): frame time, draw calls, objects, culling,
/// triangles, GPU time and memory of the latest frame with a 60-frame average, top-left over the 3D view. Values the
/// renderer cannot measure read "n/a" (never 0).
/// </summary>
internal sealed class StatisticsOverlay : IDisposable
{
    private const float TextScale = 1.25f;
    private const float Padding = 8f;
    private const float Margin = 10f;
    private static readonly Vector3 Background = new(0.07f, 0.07f, 0.09f);
    private static readonly Vector3 Label = new(0.70f, 0.74f, 0.80f);
    private static readonly Vector3 Value = new(1f, 1f, 1f);
    private static readonly Vector3 Warn = new(1f, 0.72f, 0.30f);

    private IUiRenderer _ui = null!;
    private readonly List<(string Label, string Value, bool Warn)> _rows = [];

    public bool Visible { get; set; }

    internal void Initialize(IUiBackend ui) => _ui = ui.CreateRenderer();

    /// <summary>The rows the overlay shows for a frame (also used by tests and the log).</summary>
    internal static List<(string Label, string Value, bool Warn)> Rows(RenderFrameStatistics? s)
    {
        var rows = new List<(string, string, bool)>();
        if (s is null)
        {
            rows.Add(("Renderer", "no frame yet", false));
            return rows;
        }

        var avgFrame = RenderStatistics.Average("FrameCpuMs");
        rows.Add(("Renderer", s.Backend.Length > 0 ? $"{s.Renderer} · {s.Backend}" : s.Renderer, s.Renderer == "Classic"));
        rows.Add(("Frame CPU", Ms(s.FrameCpuMs) + (avgFrame is { } a ? $"  (avg {a.ToString("0.0", CultureInfo.InvariantCulture)})" : string.Empty),
            s.FrameCpuMs > 16.7));
        rows.Add(("  update / scene", $"{Ms(s.UpdateCpuMs)} / {Ms(s.SceneCpuMs)}", false));
        rows.Add(("GPU (3D view)", Ms(s.GpuMs), s.GpuMs > 16.7));
        rows.Add(("Draw calls", $"{N(s.DrawCalls)}  (surface {N(s.SurfaceDrawCalls)}, shadow {N(s.ShadowDrawCalls)}, post {N(s.PostPasses)})",
            s.DrawCalls > 2000));
        rows.Add(("Objects", $"{N(s.ObjectsDrawn)} drawn of {N(s.VisibleObjects)}, {N(s.ObjectsCulled)} culled", false));
        rows.Add(("Triangles", N(s.Triangles), s.Triangles > 3_000_000));
        rows.Add(("Lights / shadow maps", $"{N(s.Lights)} / {N(s.ShadowMapsRendered)}", false));
        rows.Add(("Material / program changes", $"{N(s.MaterialChanges)} / {N(s.ProgramChanges)}", false));
        rows.Add(("Texture binds", N(s.TextureBinds), false));
        rows.Add(("GPU memory", Bytes(s.GpuBytes) + $"  ({N(s.Textures)} textures, {N(s.Meshes)} meshes)", false));
        rows.Add(("Managed memory", Bytes(s.ManagedBytes), false));
        return rows;
    }

    public void Render(int screenWidth, int screenHeight, float dpiScale, float left, float top)
    {
        if (!Visible)
        {
            return;
        }

        _rows.Clear();
        _rows.AddRange(Rows(RenderStatistics.Latest));
        _ui.BeginBatch(dpiScale);
        var line = _ui.MeasureLineHeight(TextScale);
        var labelWidth = 0f;
        var valueWidth = 0f;
        foreach (var row in _rows)
        {
            labelWidth = global::System.Math.Max(labelWidth, _ui.MeasureWidth(row.Label, TextScale));
            valueWidth = global::System.Math.Max(valueWidth, _ui.MeasureWidth(row.Value, TextScale));
        }

        var x = left + Margin;
        var y = top + Margin;
        var width = Padding * 3f + labelWidth + valueWidth;
        var height = Padding * 2f + line * _rows.Count;
        _ui.DrawRect(x, y, width, height, Background, 0.82f);
        var rowY = y + Padding;
        foreach (var row in _rows)
        {
            _ui.DrawString(x + Padding, rowY, row.Label, Label, TextScale);
            _ui.DrawString(x + Padding * 2f + labelWidth, rowY, row.Value, row.Warn ? Warn : Value, TextScale);
            rowY += line;
        }

        _ui.Flush(screenWidth, screenHeight);
    }

    private static string N(int? value) => value is { } v ? v.ToString("#,0", CultureInfo.InvariantCulture) : "n/a";

    private static string Ms(double? value) => value is { } v ? v.ToString("0.00", CultureInfo.InvariantCulture) + " ms" : "n/a";

    private static string Bytes(long? value) => value is { } v
        ? (v >= 1 << 20 ? (v / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB" : (v / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB")
        : "n/a";

    public void Dispose() => _ui?.Dispose();
}
