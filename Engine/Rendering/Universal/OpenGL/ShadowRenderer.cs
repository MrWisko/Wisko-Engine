using OpenTK.Graphics.OpenGL4;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// Draws items into depth-only targets (shadow maps, the depth prepass): one program for rigid meshes and one for
/// skinned ones, alpha cut-outs honoured, bone palettes uploaded per skinned draw.
/// </summary>
internal sealed class DepthDrawer : IDisposable
{
    /// <summary>Copies of one mesh per instanced draw (the InstanceBlock's array size in depth.vert).</summary>
    public const int MaxInstances = 128;

    /// <summary>The uniform-buffer binding point of the InstanceBlock (bones use 0, lights 1, surface instances 3).</summary>
    public const int InstanceBindingPoint = 2;

    private readonly GlProgram? _instanced;
    private readonly GlProgram? _instancedDistance;
    private readonly float[] _instanceData = new float[MaxInstances * 16];
    private readonly List<int> _batchable = [];
    private BatchKey[] _batchKeys = new BatchKey[256];

    private struct BatchKey
    {
        public int Mesh, Cull, Index;
    }

    private sealed class BatchKeyComparer : IComparer<BatchKey>
    {
        public static readonly BatchKeyComparer Instance = new();

        public int Compare(BatchKey a, BatchKey b)
        {
            var c = a.Mesh.CompareTo(b.Mesh);
            if (c == 0) c = a.Cull.CompareTo(b.Cull);
            return c != 0 ? c : a.Index.CompareTo(b.Index);
        }
    }
    private int _instanceBuffer;
    private readonly GlProgram _static;
    private readonly GlProgram _skinned;
    private readonly GlProgram _staticDistance;
    private readonly GlProgram _skinnedDistance;
    private readonly BoneUniformBuffer _bones;
    private readonly TextureSamplers _samplers;

    public DepthDrawer(GlProgram rigid, GlProgram skinned, GlProgram rigidDistance, GlProgram skinnedDistance, BoneUniformBuffer bones,
        TextureSamplers samplers, GlProgram? instanced = null, GlProgram? instancedDistance = null)
    {
        _instanced = instanced;
        _instancedDistance = instancedDistance;
        if (instanced is not null && instancedDistance is not null)
        {
            _instanceBuffer = GL.GenBuffer();
            GL.BindBuffer(BufferTarget.UniformBuffer, _instanceBuffer);
            GL.BufferData(BufferTarget.UniformBuffer, MaxInstances * 64, IntPtr.Zero, BufferUsageHint.StreamDraw);
            GL.BindBuffer(BufferTarget.UniformBuffer, 0);
            foreach (var program in new[] { instanced, instancedDistance })
            {
                program.BindBlock("InstanceBlock", InstanceBindingPoint);
            }
        }

        _static = rigid;
        _skinned = skinned;
        _staticDistance = rigidDistance;
        _skinnedDistance = skinnedDistance;
        _bones = bones;
        _samplers = samplers;
        foreach (var program in new[] { rigid, skinned, rigidDistance, skinnedDistance })
        {
            program.Sampler("uBaseColorTex", 0);
            program.BindBlock(BoneUniformBuffer.BlockName, BoneUniformBuffer.BindingPoint);
        }
    }

    /// <summary>Draw calls issued since the last <see cref="TakeDrawCalls"/>.</summary>
    public int DrawCalls { get; private set; }

    public int TakeDrawCalls()
    {
        var calls = DrawCalls;
        DrawCalls = 0;
        return calls;
    }

    /// <summary>Items drawn through instanced draws since the last <see cref="TakeInstancedItems"/>.</summary>
    public int InstancedItems { get; private set; }

    public int TakeInstancedItems()
    {
        var items = InstancedItems;
        InstancedItems = 0;
        return items;
    }

    /// <summary>Off: every item gets its own draw (benchmarks and tests compare both ways).</summary>
    public bool InstancingEnabled { get; set; } = true;

    // Cull state of an item in a pass: 0 both sides, 1 back faces culled, 2 the same for a mirrored item.
    private static int CullKey(in DrawItem item, bool cull) => cull && item.Material.Cull ? (item.Mirrored ? 2 : 1) : 0;

    // The rigid, uncut items of this pass: runs of one mesh (and cull state) become instanced draws of up to
    // MaxInstances; a mesh seen once is drawn alone, as before.
    private void DrawBatched(List<DrawItem> items, in Matrix4 viewProjection, bool distance, Vector3 lightPosition, float range, bool cull)
    {
        // Group by mesh (any stable grouping will do: depth does not depend on the order) without copying items.
        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(items);
        var n = _batchable.Count;
        if (_batchKeys.Length < n)
        {
            _batchKeys = new BatchKey[global::System.Math.Max(n, _batchKeys.Length * 2)];
        }

        for (var k = 0; k < n; k++)
        {
            ref readonly var item = ref span[_batchable[k]];
            _batchKeys[k] = new BatchKey
            {
                Mesh = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(item.Mesh), Cull = CullKey(item, cull), Index = _batchable[k]
            };
        }

        Array.Sort(_batchKeys, 0, n, BatchKeyComparer.Instance);
        for (var k = 0; k < n; k++)
        {
            _batchable[k] = _batchKeys[k].Index;
        }

        var single = distance ? _staticDistance : _static;
        var instanced = distance ? _instancedDistance! : _instanced!;
        GlProgram? current = null;
        var start = 0;
        while (start < _batchable.Count)
        {
            ref readonly var first = ref span[_batchable[start]];
            var key = CullKey(first, cull);
            var end = start + 1;
            while (end < _batchable.Count && end - start < MaxInstances
                && ReferenceEquals(span[_batchable[end]].Mesh, first.Mesh) && CullKey(span[_batchable[end]], cull) == key)
            {
                end++;
            }

            var program = end - start > 1 ? instanced : single;
            if (!ReferenceEquals(program, current))
            {
                program.Use();
                program.Set("uViewProjection", viewProjection);
                program.Set("uAlphaCutoff", 0f);
                if (distance)
                {
                    program.Set("uLightPosition", lightPosition);
                    program.Set("uDistanceRange", range);
                }

                current = program;
            }

            if (cull)
            {
                if (key != 0)
                {
                    GL.Enable(EnableCap.CullFace);
                    GL.CullFace(TriangleFace.Back);
                    GL.FrontFace(key == 2 ? FrontFaceDirection.Cw : FrontFaceDirection.Ccw);
                }
                else
                {
                    GL.Disable(EnableCap.CullFace);
                }
            }

            var mesh = (UniversalMesh)first.Mesh;
            if (end - start == 1)
            {
                program.Set("uModel", first.Model);
                mesh.Draw();
            }
            else
            {
                for (var k = start; k < end; k++)
                {
                    WriteColumnMajor(span[_batchable[k]].Model, _instanceData.AsSpan((k - start) * 16, 16));
                }

                GL.BindBufferBase(BufferRangeTarget.UniformBuffer, InstanceBindingPoint, _instanceBuffer);
                GL.BindBuffer(BufferTarget.UniformBuffer, _instanceBuffer);
                GL.BufferData(BufferTarget.UniformBuffer, MaxInstances * 64, IntPtr.Zero, BufferUsageHint.StreamDraw); // orphan: no wait on the last draw
                GL.BufferSubData(BufferTarget.UniformBuffer, IntPtr.Zero, (end - start) * 64, _instanceData);
                GL.BindBuffer(BufferTarget.UniformBuffer, 0);
                mesh.DrawInstanced(end - start);
                InstancedItems += end - start;
            }

            DrawCalls++;
            start = end;
        }
    }

    // As GlProgram writes a mat4 uniform: column by column (std140's default for mat4).
    private static void WriteColumnMajor(in Matrix4 m, Span<float> f)
    {
        f[0] = m.M11; f[1] = m.M21; f[2] = m.M31; f[3] = m.M41;
        f[4] = m.M12; f[5] = m.M22; f[6] = m.M32; f[7] = m.M42;
        f[8] = m.M13; f[9] = m.M23; f[10] = m.M33; f[11] = m.M43;
        f[12] = m.M14; f[13] = m.M24; f[14] = m.M34; f[15] = m.M44;
    }

    public void Dispose()
    {
        if (_instanceBuffer != 0)
        {
            GL.DeleteBuffer(_instanceBuffer);
            _instanceBuffer = 0;
        }
    }

    /// <summary>
    /// Draws the items <paramref name="include"/> accepts with <paramref name="viewProjection"/>. Distance mode
    /// (point-light cube faces) writes distance to <paramref name="lightPosition"/> / <paramref name="range"/> as depth.
    /// <paramref name="cull"/> culls back faces exactly as the surface pass does (the depth prepass must match it, or a
    /// culled single-sided face would still hide what is behind it); shadow maps draw both sides.
    /// </summary>
    public void Draw(List<DrawItem> items, in Matrix4 viewProjection, DrawItemFilter include, bool distance = false,
        Vector3 lightPosition = default, float range = 0f, bool cull = false)
    {
        GlProgram? current = null;
        var instancing = InstancingEnabled && UniversalTuning.SubmissionOptimizations && _instanceBuffer != 0;
        _batchable.Clear();
        var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(items);
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var item = ref span[i];
            if (!include(item))
            {
                continue;
            }

            var skinned = item.Mesh.Skinned && item.Palette is { Length: > 0 };

            // Rigid, not cut out: drawn below, copies of one mesh together (depth does not depend on the order).
            if (instancing && !skinned && item.Material.AlphaMode != AlphaMode.Mask)
            {
                _batchable.Add(i);
                continue;
            }
            var program = (skinned, distance) switch
            {
                (true, true) => _skinnedDistance,
                (true, false) => _skinned,
                (false, true) => _staticDistance,
                _ => _static
            };
            if (!ReferenceEquals(program, current))
            {
                program.Use();
                program.Set("uViewProjection", viewProjection);
                if (distance)
                {
                    program.Set("uLightPosition", lightPosition);
                    program.Set("uDistanceRange", range);
                }

                current = program;
            }

            ref readonly var material = ref item.Material;
            if (cull && material.Cull)
            {
                GL.Enable(EnableCap.CullFace);
                GL.CullFace(TriangleFace.Back);
                GL.FrontFace(item.Mirrored ? FrontFaceDirection.Cw : FrontFaceDirection.Ccw);
            }
            else if (cull)
            {
                GL.Disable(EnableCap.CullFace);
            }

            var masked = material.AlphaMode == AlphaMode.Mask;
            program.Set("uModel", item.Model);
            program.Set("uAlphaCutoff", masked ? material.AlphaCutoff : 0f);
            if (masked)
            {
                program.Set("uBaseAlpha", material.Opacity);
                program.Set("uHasBaseTexture", material.BaseTexture is not null ? 1 : 0);
                program.Set("uUvScale", material.UvScaleX, material.UvScaleY);
                program.Set("uUvOffset", material.UvOffsetX, material.UvOffsetY);
                GL.ActiveTexture(TextureUnit.Texture0);
                GL.BindTexture(TextureTarget.Texture2D, material.BaseTexture?.Id ?? 0);
                _samplers.Bind(0, material.WrapOf(0));
            }

            if (skinned)
            {
                _bones.Upload(item.Palette!);
            }

            ((UniversalMesh)item.Mesh).Draw();
            DrawCalls++;
        }

        if (_batchable.Count > 0)
        {
            DrawBatched(items, viewProjection, distance, lightPosition, range, cull);
        }

        TextureSamplers.Unbind(0, 1);
        if (cull)
        {
            GL.Disable(EnableCap.CullFace);
            GL.FrontFace(FrontFaceDirection.Ccw);
        }
    }
}


/// <summary>
/// Real-time shadows (docs/graphics.md, "Shadows"):
/// <list type="bullet">
/// <item>Sun: 1-4 cascades over the shadow distance, each fitted around its slice of the view in a sphere and snapped to
/// whole shadow-map texels, so shadows do not shimmer as the camera moves; faded out at the far end.</item>
/// <item>Spot lights: one tile each of a shared depth atlas (quality: 0-8 lights).</item>
/// <item>Point lights: a distance cube map each (quality: 0-2 lights; six views each, so they are the costliest).</item>
/// </list>
/// Spot and point maps are re-rendered only when their light, or anything within its range, changed (moved, resized,
/// animated, or its material's casting changed). Depth bias (in texels) plus a normal offset fight acne; slope-scaled
/// polygon offset is applied while rendering. Transparent (blend) materials cast no shadow; alpha-masked ones cut out.
/// </summary>
internal sealed class ShadowRenderer : IDisposable
{
    public const int MaxSpotShadows = ShadowPlanning.MaxSpotShadows;
    public const int MaxPointShadows = ShadowPlanning.MaxPointShadows;
    private const int AtlasColumns = ShadowPlanning.AtlasColumns;
    private const int AtlasRows = ShadowPlanning.AtlasRows;

    private int _sunArray;
    private int _sunFbo;
    private int _sunSize;
    private int _sunLayers;
    private int _spotAtlas;
    private int _spotFbo;
    private int _spotTile;
    private readonly int[] _pointCubes = new int[MaxPointShadows];
    private readonly int[] _pointSizes = new int[MaxPointShadows];
    private int _pointFbo;
    private readonly long[] _spotSignatures = new long[MaxSpotShadows];
    private readonly long[] _pointSignatures = new long[MaxPointShadows];
    private readonly SunCascadePlan _sun = new();
    private readonly Matrix4[] _spotMatrices = new Matrix4[MaxSpotShadows];
    private readonly float[] _spotRects = new float[MaxSpotShadows * 4];
    private readonly float[] _spotTexels = new float[MaxSpotShadows * 4];

    public bool SunActive { get; private set; }

    /// <summary>The last fitted sun cascades (valid while <see cref="SunActive"/>).</summary>
    public SunCascadePlan Sun => _sun;

    public int CascadeCount => _sun.Count;

    public float[] CascadeFar => _sun.Far;

    public float[] CascadeTexel => _sun.Texel;

    public float FadeStart => _sun.FadeStart;

    public ReadOnlySpan<Matrix4> SunMatrices => _sun.ShadowMatrices.AsSpan(0, global::System.Math.Max(CascadeCount, 1));

    public int SunTexture => _sunArray;

    public int SpotAtlas => _spotAtlas;

    public ReadOnlySpan<Matrix4> SpotMatrices => _spotMatrices;

    public ReadOnlySpan<float> SpotRects => _spotRects;

    public ReadOnlySpan<float> SpotTexels => _spotTexels;

    public int PointCube(int slot) => _pointCubes[slot];

    /// <summary>Shadow maps rendered (not reused) last frame: sun cascades, spot tiles, point faces.</summary>
    public int MapsRendered { get; private set; }

    public long Bytes { get; private set; }

    public void BeginFrame() => MapsRendered = 0;

    // ---- sun ----

    public void RenderSun(DepthDrawer drawer, List<DrawItem> items, in ViewSetup view, Vector3 towardSun, int cascades, int resolution, float distance)
    {
        SunActive = false;
        if (!SunCascadePlan.Casts(cascades, towardSun))
        {
            return;
        }

        EnsureSunTargets(resolution, cascades);
        if (_sunArray == 0)
        {
            return;
        }

        _sun.Fit(view, towardSun, cascades, resolution, distance);

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _sunFbo);
        GL.Viewport(0, 0, resolution, resolution);
        GL.Enable(EnableCap.DepthTest);
        GL.DepthFunc(DepthFunction.Less);
        GL.DepthMask(true);
        GL.ColorMask(false, false, false, false);
        GL.Disable(EnableCap.CullFace);
        GL.Enable(EnableCap.PolygonOffsetFill);
        GL.PolygonOffset(1.6f, 2f);

        for (var c = 0; c < cascades; c++)
        {
            GL.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, _sunArray, 0, c);
            GL.Clear(ClearBufferMask.DepthBufferBit);
            var cascade = c;
            drawer.Draw(items, _sun.ViewProjections[c], (in DrawItem item) => _sun.Includes(cascade, item));
            MapsRendered++;
        }

        GL.Disable(EnableCap.PolygonOffsetFill);
        GL.ColorMask(true, true, true, true);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        SunActive = true;
    }

    // ---- spot and point lights ----

    /// <summary>
    /// Gives shadow slots to the lights that want them (strongest first, up to the quality's limits) and renders the
    /// maps that changed. Writes each light's ShadowSlot (-1 none, 0-7 spot tile, 100+ point cube).
    /// </summary>
    public void RenderLights(DepthDrawer drawer, List<LightRecord> lights, List<DrawItem> items, int maxSpot, int spotTile, int maxPoint, int pointSize)
    {
        var (spots, points) = ShadowPlanning.Choose(lights, maxSpot, maxPoint);
        if (spots.Count == 0 && points.Count == 0)
        {
            return;
        }

        GL.Enable(EnableCap.DepthTest);
        GL.DepthFunc(DepthFunction.Less);
        GL.DepthMask(true);
        GL.ColorMask(false, false, false, false);
        GL.Disable(EnableCap.CullFace);
        GL.Enable(EnableCap.PolygonOffsetFill);
        GL.PolygonOffset(1.2f, 2f);

        if (spots.Count > 0)
        {
            EnsureSpotAtlas(spotTile);
            for (var s = 0; s < spots.Count && _spotAtlas != 0; s++)
            {
                var index = spots[s];
                var light = lights[index];
                light.ShadowSlot = s;
                lights[index] = light;
                RenderSpot(drawer, items, light, s);
            }
        }

        GL.PolygonOffset(1.0f, 1f);
        for (var p = 0; p < points.Count; p++)
        {
            var index = points[p];
            var light = lights[index];
            if (!EnsurePointCube(p, pointSize))
            {
                continue;
            }

            light.ShadowSlot = 100 + p;
            lights[index] = light;
            RenderPoint(drawer, items, light, p);
        }

        GL.Disable(EnableCap.PolygonOffsetFill);
        GL.ColorMask(true, true, true, true);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
    }

    private void RenderSpot(DepthDrawer drawer, List<DrawItem> items, in LightRecord light, int slot)
    {
        var viewProjection = ShadowPlanning.SpotViewProjection(light);
        _spotMatrices[slot] = viewProjection;
        var (col, row) = ShadowPlanning.SpotTile(slot, _spotRects.AsSpan(slot * 4, 4));
        _spotTexels[slot * 4] = 1f / (_spotTile * AtlasColumns);

        var signature = ShadowPlanning.Signature(light, items);
        if (signature == _spotSignatures[slot])
        {
            return;
        }

        _spotSignatures[slot] = signature;
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _spotFbo);
        GL.Viewport(col * _spotTile, row * _spotTile, _spotTile, _spotTile);
        GL.Enable(EnableCap.ScissorTest);
        GL.Scissor(col * _spotTile, row * _spotTile, _spotTile, _spotTile);
        GL.Clear(ClearBufferMask.DepthBufferBit);
        GL.Disable(EnableCap.ScissorTest);
        var position = light.Position;
        var range = light.Range;
        drawer.Draw(items, viewProjection, (in DrawItem item) => ShadowPlanning.Casts(item) && ShadowPlanning.Near(item, position, range));
        MapsRendered++;
    }

    private void RenderPoint(DepthDrawer drawer, List<DrawItem> items, in LightRecord light, int slot)
    {
        var signature = ShadowPlanning.Signature(light, items);
        if (signature == _pointSignatures[slot])
        {
            return;
        }

        _pointSignatures[slot] = signature;
        var size = _pointSizes[slot];
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _pointFbo);
        GL.Viewport(0, 0, size, size);
        var position = light.Position;
        var range = light.Range;
        for (var face = 0; face < 6; face++)
        {
            GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.TextureCubeMapPositiveX + face, _pointCubes[slot], 0);
            GL.Clear(ClearBufferMask.DepthBufferBit);
            var viewProjection = ShadowPlanning.PointFaceViewProjection(position, range, face);
            drawer.Draw(items, viewProjection, (in DrawItem item) => ShadowPlanning.Casts(item) && ShadowPlanning.Near(item, position, range), distance: true, position, range);
            MapsRendered++;
        }
    }

    /// <summary>Cube-map face directions and up vectors (OpenGL's face orientation).</summary>
    public static (Vector3 Forward, Vector3 Up)[] CubeFaces => ShadowPlanning.CubeFaces;

    /// <summary>Forgets cached spot and point maps (scene or settings changed wholesale).</summary>
    public void Invalidate()
    {
        Array.Clear(_spotSignatures);
        Array.Clear(_pointSignatures);
    }

    private void EnsureSunTargets(int size, int layers)
    {
        if (_sunArray != 0 && _sunSize == size && _sunLayers == layers)
        {
            return;
        }

        DisposeSun();
        _sunSize = size;
        _sunLayers = layers;
        _sunArray = GL.GenTexture();
        GL.BindTexture(TextureTarget.Texture2DArray, _sunArray);
        GL.TexImage3D(TextureTarget.Texture2DArray, 0, PixelInternalFormat.DepthComponent24, size, size, layers, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, IntPtr.Zero);
        SetShadowSampling(TextureTarget.Texture2DArray);
        GL.BindTexture(TextureTarget.Texture2DArray, 0);
        _sunFbo = GlResources.Framebuffer();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _sunFbo);
        GL.DrawBuffer(DrawBufferMode.None);
        GL.ReadBuffer(ReadBufferMode.None);
        GL.FramebufferTextureLayer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, _sunArray, 0, 0);
        if (!GlResources.Complete("sun shadows"))
        {
            DisposeSun();
        }

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        UpdateBytes();
    }

    private void EnsureSpotAtlas(int tile)
    {
        if (_spotAtlas != 0 && _spotTile == tile)
        {
            return;
        }

        DisposeSpot();
        _spotTile = tile;
        _spotAtlas = GlResources.DepthTexture2D(tile * AtlasColumns, tile * AtlasRows, stencil: false, compare: true);
        _spotFbo = GlResources.Framebuffer();
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _spotFbo);
        GL.DrawBuffer(DrawBufferMode.None);
        GL.ReadBuffer(ReadBufferMode.None);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.Texture2D, _spotAtlas, 0);
        if (!GlResources.Complete("spot shadow atlas"))
        {
            DisposeSpot();
        }

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        Array.Clear(_spotSignatures);
        UpdateBytes();
    }

    private bool EnsurePointCube(int slot, int size)
    {
        if (_pointCubes[slot] != 0 && _pointSizes[slot] == size)
        {
            return true;
        }

        DeleteCube(slot);
        _pointSizes[slot] = size;
        var id = GL.GenTexture();
        GL.BindTexture(TextureTarget.TextureCubeMap, id);
        for (var face = 0; face < 6; face++)
        {
            GL.TexImage2D(TextureTarget.TextureCubeMapPositiveX + face, 0, PixelInternalFormat.DepthComponent24, size, size, 0, PixelFormat.DepthComponent, PixelType.UnsignedInt, IntPtr.Zero);
        }

        SetShadowSampling(TextureTarget.TextureCubeMap);
        GL.TexParameter(TextureTarget.TextureCubeMap, TextureParameterName.TextureWrapR, (int)TextureWrapMode.ClampToEdge);
        GL.BindTexture(TextureTarget.TextureCubeMap, 0);
        _pointCubes[slot] = id;
        if (_pointFbo == 0)
        {
            _pointFbo = GlResources.Framebuffer();
            GL.BindFramebuffer(FramebufferTarget.Framebuffer, _pointFbo);
            GL.DrawBuffer(DrawBufferMode.None);
            GL.ReadBuffer(ReadBufferMode.None);
        }

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _pointFbo);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, TextureTarget.TextureCubeMapPositiveX, id, 0);
        var ok = GlResources.Complete("point shadow cube");
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        if (!ok)
        {
            DeleteCube(slot);
            return false;
        }

        _pointSignatures[slot] = 0;
        UpdateBytes();
        return true;
    }

    private static void SetShadowSampling(TextureTarget target)
    {
        GL.TexParameter(target, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        GL.TexParameter(target, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.TexParameter(target, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(target, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        GL.TexParameter(target, TextureParameterName.TextureCompareMode, (int)TextureCompareMode.CompareRefToTexture);
        GL.TexParameter(target, TextureParameterName.TextureCompareFunc, (int)All.Lequal);
    }

    private void UpdateBytes() =>
        Bytes = (long)_sunSize * _sunSize * _sunLayers * 4 * (_sunArray != 0 ? 1 : 0)
            + (_spotAtlas != 0 ? (long)_spotTile * AtlasColumns * _spotTile * AtlasRows * 4 : 0)
            + Enumerable.Range(0, MaxPointShadows).Sum(i => _pointCubes[i] != 0 ? (long)_pointSizes[i] * _pointSizes[i] * 6 * 4 : 0);

    private void DisposeSun()
    {
        if (_sunArray != 0)
        {
            GL.DeleteTexture(_sunArray);
            _sunArray = 0;
        }

        GlResources.DeleteFramebuffer(ref _sunFbo);
        _sunSize = _sunLayers = 0;
    }

    private void DisposeSpot()
    {
        GlResources.DeleteTexture(ref _spotAtlas);
        GlResources.DeleteFramebuffer(ref _spotFbo);
        _spotTile = 0;
    }

    private void DeleteCube(int slot)
    {
        if (_pointCubes[slot] != 0)
        {
            GL.DeleteTexture(_pointCubes[slot]);
            _pointCubes[slot] = 0;
            _pointSizes[slot] = 0;
        }
    }

    public void Dispose()
    {
        DisposeSun();
        DisposeSpot();
        for (var i = 0; i < MaxPointShadows; i++)
        {
            DeleteCube(i);
        }

        GlResources.DeleteFramebuffer(ref _pointFbo);
        Bytes = 0;
    }
}
