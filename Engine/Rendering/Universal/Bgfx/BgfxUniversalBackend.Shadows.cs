using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using BgfxNative = global::Bgfx.bgfx;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// Real-time shadows on Metal (OpenGL: <see cref="ShadowRenderer"/>), from the same plan:
/// <list type="bullet">
/// <item>Sun: the <see cref="SunCascadePlan"/> cascades into a 32-bit depth 2D array (one frame buffer per layer; at least
/// two layers so it is an array texture), looked up through <see cref="ClipConventions.ShadowLookup"/>.</item>
/// <item>Spot lights: one tile each of a 4x2 depth atlas, the planner's slots and cache signatures.</item>
/// <item>Point lights: distance cube maps (the depth written is the distance to the light / range), at most 2, faces
/// mirrored vertically for Metal so the cube matches OpenGL's layout.</item>
/// </list>
/// Depth bias: the OpenGL polygon offsets as bgfx view depth bias (slope 1.6/1.2/1.0, constant 2/2/1). Metal stores
/// 32-bit float depth where OpenGL uses 24-bit fixed point, so acne and peter-panning can differ slightly (measured).
/// Skinned casters draw from M7.
/// </summary>
internal sealed unsafe partial class BgfxUniversalBackend
{
    private BgfxNative.ProgramHandle _depthDistance;
    private BgfxNative.TextureHandle _sunArray = BgfxHandles.NoTexture, _spotAtlas = BgfxHandles.NoTexture;
    private readonly BgfxNative.FrameBufferHandle[] _sunFrameBuffers = Enumerable.Repeat(BgfxHandles.NoFrameBuffer, SunCascadePlan.MaxCascades).ToArray();
    private BgfxNative.FrameBufferHandle _spotFrameBuffer = BgfxHandles.NoFrameBuffer;
    private readonly BgfxNative.TextureHandle[] _pointCubes = [BgfxHandles.NoTexture, BgfxHandles.NoTexture];
    private readonly BgfxNative.FrameBufferHandle[] _pointFrameBuffers = Enumerable.Repeat(BgfxHandles.NoFrameBuffer, ShadowPlanning.MaxPointShadows * 6).ToArray();
    private readonly int[] _pointSizes = new int[ShadowPlanning.MaxPointShadows];
    private readonly long[] _spotSignatures = new long[ShadowPlanning.MaxSpotShadows];
    private readonly long[] _pointSignatures = new long[ShadowPlanning.MaxPointShadows];
    private readonly Matrix4[] _spotLookups = new Matrix4[ShadowPlanning.MaxSpotShadows];
    private readonly float[] _spotRects = new float[ShadowPlanning.MaxSpotShadows * 4];
    private readonly float[] _spotTexels = new float[ShadowPlanning.MaxSpotShadows * 4];
    private readonly SunCascadePlan _sun = new();
    private int _sunSize, _sunLayers, _spotTile, _shadowMapsRendered;
    private bool _sunActive;

    /// <summary>Bytes of the shadow maps (32-bit depth).</summary>
    private long ShadowBytes =>
        (_sunArray.Valid ? (long)_sunSize * _sunSize * _sunLayers * 4 : 0)
        + (_spotAtlas.Valid ? (long)_spotTile * ShadowPlanning.AtlasColumns * _spotTile * ShadowPlanning.AtlasRows * 4 : 0)
        + Enumerable.Range(0, ShadowPlanning.MaxPointShadows).Sum(i => _pointCubes[i].Valid ? (long)_pointSizes[i] * _pointSizes[i] * 6 * 4 : 0);

    private int ShadowFrameBuffers =>
        _sunFrameBuffers.Count(f => f.Valid) + (_spotFrameBuffer.Valid ? 1 : 0) + _pointFrameBuffers.Count(f => f.Valid);

    private const ulong DepthOnly = (ulong)(BgfxNative.StateFlags.WriteZ | BgfxNative.StateFlags.DepthTestLess);

    private static ulong ShadowSampling => (ulong)BgfxNative.TextureFlags.Rt
        | (ulong)(BgfxNative.SamplerFlags.CompareLequal | BgfxNative.SamplerFlags.UClamp | BgfxNative.SamplerFlags.VClamp | BgfxNative.SamplerFlags.WClamp);

    // ---- spot and point lights (view-independent, at the start of the frame) ----

    /// <summary>
    /// Gives shadow slots to the lights that want them (the planner's choice), renders the maps whose signature changed,
    /// and writes each light's slot (-1 none, 0-7 spot tile, 100+ point cube) before the lights are packed.
    /// </summary>
    private void RenderLightShadows()
    {
        var lights = _scene.Lights;
        var (spots, points) = ShadowPlanning.Choose(lights, _plan.MaxSpotShadows, _plan.MaxPointShadows);
        if (spots.Count > 0)
        {
            EnsureSpotAtlas(_plan.Quality.SpotShadowResolution);
            for (var s = 0; s < spots.Count && _spotFrameBuffer.Valid; s++)
            {
                var index = spots[s];
                var light = lights[index];
                light.ShadowSlot = s;
                lights[index] = light;
                RenderSpot(light, s);
            }
        }

        for (var p = 0; p < points.Count; p++)
        {
            var index = points[p];
            var light = lights[index];
            if (!EnsurePointCube(p, _plan.Quality.PointShadowResolution))
            {
                continue;
            }

            light.ShadowSlot = 100 + p;
            lights[index] = light;
            RenderPoint(light, p);
        }
    }

    private void RenderSpot(in LightRecord light, int slot)
    {
        var viewProjection = ShadowPlanning.SpotViewProjection(light);
        _spotLookups[slot] = ClipConventions.Metal.ShadowClip(viewProjection);
        var (col, row) = ShadowPlanning.SpotTile(slot, _spotRects.AsSpan(slot * 4, 4));
        _spotTexels[slot * 4] = 1f / (_spotTile * ShadowPlanning.AtlasColumns);
        var signature = ShadowPlanning.Signature(light, _scene.Items);
        if (signature == _spotSignatures[slot])
        {
            return;
        }

        _spotSignatures[slot] = signature;
        // The tile's rows run top-down on Metal; the lookup matrix mirrors y to match (ClipConventions.ShadowClip).
        var view = ShadowView("U spot shadow", _spotFrameBuffer, col * _spotTile, row * _spotTile, _spotTile, viewProjection, 1.2f, 2);
        var position = light.Position;
        var range = light.Range;
        DrawCasters(view, item => ShadowPlanning.Casts(item) && ShadowPlanning.Near(item, position, range), distance: false, position, range);
        _shadowMapsRendered++;
    }

    private void RenderPoint(in LightRecord light, int slot)
    {
        var signature = ShadowPlanning.Signature(light, _scene.Items);
        if (signature == _pointSignatures[slot])
        {
            return;
        }

        _pointSignatures[slot] = signature;
        var size = _pointSizes[slot];
        var position = light.Position;
        var range = light.Range;
        for (var face = 0; face < 6; face++)
        {
            var viewProjection = ShadowPlanning.PointFaceViewProjection(position, range, face);
            // Metal renders a face's top row first: mirror y so the face holds what OpenGL's does (the depth written is
            // the distance, so the projection's depth does not matter).
            var mirrored = Matrix4.Multiply(MirrorY, viewProjection);
            var view = ShadowView("U point shadow", _pointFrameBuffers[slot * 6 + face], 0, 0, size, mirrored, 1.0f, 1);
            DrawCasters(view, item => ShadowPlanning.Casts(item) && ShadowPlanning.Near(item, position, range), distance: true, position, range);
            _shadowMapsRendered++;
        }
    }

    // ---- sun (per view) ----

    private void RenderSunShadows(in ViewSetup view)
    {
        _sunActive = false;
        if (!_plan.SunShadows || !SunCascadePlan.Casts(_plan.SunCascades, _plan.Lighting.TowardSun))
        {
            return;
        }

        var cascades = _plan.SunCascades;
        var resolution = _plan.SunShadowResolution;
        EnsureSunTargets(resolution, cascades);
        if (!_sunArray.Valid)
        {
            return;
        }

        _sun.Fit(view, _plan.Lighting.TowardSun, cascades, resolution, _plan.SunShadowDistance);
        for (var c = 0; c < cascades; c++)
        {
            var target = ShadowView("U sun shadow", _sunFrameBuffers[c], 0, 0, resolution, _sun.ViewProjections[c], 1.6f, 2);
            var cascade = c;
            DrawCasters(target, item => _sun.Includes(cascade, item), distance: false, Vector3.Zero, 0f);
            _shadowMapsRendered++;
        }

        _sunActive = true;
    }

    /// <summary>The frame's shadow uniforms and samplers for the surface shader (dummies where a kind is off).</summary>
    private void BindShadows()
    {
        if (_sunActive)
        {
            for (var c = 0; c < SunCascadePlan.MaxCascades; c++)
            {
                var lookup = ClipConventions.Metal.ShadowLookup(_sun.ViewProjections[global::System.Math.Min(c, _sun.Count - 1)]);
                fixed (float* m = _mat)
                {
                    WriteColumnMajor(lookup, m + c * 16);
                }
            }

            fixed (float* m = _mat)
            {
                BgfxNative.set_uniform(_uniforms[(int)BgfxUniversalUniform.u_sunShadowMatrix], m, SunCascadePlan.MaxCascades);
            }

            SetVec4(BgfxUniversalUniform.u_cascadeFar, _sun.Far[0], _sun.Far[1], _sun.Far[2], _sun.Far[3]);
            SetVec4(BgfxUniversalUniform.u_cascadeTexel, _sun.Texel[0], _sun.Texel[1], _sun.Texel[2], _sun.Texel[3]);
            SetVec4(BgfxUniversalUniform.u_shadowMapSize, _sunSize, 0f, 0f, 0f);
        }

        // Spot lookups (8 mat4) and atlas tiles; the lights' slots say which are used.
        fixed (float* m = _mat)
        {
            for (var s = 0; s < ShadowPlanning.MaxSpotShadows; s++)
            {
                WriteColumnMajor(_spotLookups[s], m + s * 16);
            }

            BgfxNative.set_uniform(_uniforms[(int)BgfxUniversalUniform.u_spotShadowMatrix], m, ShadowPlanning.MaxSpotShadows);
        }

        SetVec4s(BgfxUniversalUniform.u_spotShadowRect, _spotRects, ShadowPlanning.MaxSpotShadows);
        SetVec4s(BgfxUniversalUniform.u_spotShadowTexel, _spotTexels, ShadowPlanning.MaxSpotShadows);
        SetTexture(5, BgfxUniversalUniform.s_sunShadow, _sunActive ? _sunArray : _dummySun, uint.MaxValue);
        SetTexture(6, BgfxUniversalUniform.s_spotShadow, _spotAtlas.Valid ? _spotAtlas : _dummySpot, uint.MaxValue);
        SetTexture(7, BgfxUniversalUniform.s_pointShadow0, _pointCubes[0].Valid ? _pointCubes[0] : _dummyPoint, uint.MaxValue);
        SetTexture(8, BgfxUniversalUniform.s_pointShadow1, _pointCubes[1].Valid ? _pointCubes[1] : _dummyPoint, uint.MaxValue);
    }

    // ---- passes ----

    // A depth view into a shadow frame buffer: the tile's rect, its depth cleared, the light's projection with Metal's
    // 0..1 depth, OpenGL's polygon offset as depth bias, draws in order.
    private ushort ShadowView(string name, BgfxNative.FrameBufferHandle frameBuffer, int x, int y, int size, in Matrix4 glViewProjection, float slope, int constant)
    {
        var view = TakeView(name);
        BgfxNative.set_view_frame_buffer(view, frameBuffer);
        BgfxNative.set_view_rect(view, (short)x, (short)y, (ushort)size, (ushort)size, 0f, 1f);
        BgfxNative.set_view_clear(view, (ushort)BgfxNative.ClearFlags.Depth, 0, 1f, 0);
        BgfxNative.set_view_depth_bias(view, constant, slope, 0f);
        var identity = stackalloc float[16];
        var projection = stackalloc float[16];
        WriteColumnMajor(Matrix4.Identity, identity);
        WriteColumnMajor(ClipConventions.Metal.Projection(glViewProjection), projection);
        BgfxNative.set_view_transform(view, identity, projection);
        BgfxNative.touch(view);
        return view;
    }

    // Depth-only draws of the casters (both faces, alpha cut-outs honoured); distance mode writes distance / range.
    private void DrawCasters(ushort view, Func<DrawItem, bool> include, bool distance, Vector3 lightPosition, float range)
    {
        var items = _scene.Items;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (!include(item) || item.Mesh is not BgfxUniversalMesh { Valid: true } mesh || (mesh.Skinned && item.Palette is { Length: > 0 }))
            {
                continue;
            }

            var material = item.Material;
            var masked = material.AlphaMode == AlphaMode.Mask;
            SetTransform(item.Model);
            Vec4(0, masked ? material.AlphaCutoff : 0f, material.Opacity, masked && material.BaseTexture is not null ? 1f : 0f, material.UvScaleX);
            Vec4(1, material.UvScaleY, material.UvOffsetX, material.UvOffsetY, 0f);
            Vec4(2, lightPosition.X, lightPosition.Y, lightPosition.Z, distance ? range : 0f);
            SetVec4s(BgfxUniversalUniform.u_depthParams, 3);
            MaterialTexture(0, BgfxUniversalUniform.s_baseColor, masked ? material.BaseTexture : null, _white!, material.WrapOf(0));
            BgfxNative.set_vertex_buffer(0, mesh.Vertices, 0, mesh.VertexCount);
            BgfxNative.set_index_buffer(mesh.Indices, 0, (uint)mesh.IndexCount);
            BgfxNative.set_state(DepthOnly, 0);
            BgfxNative.submit(view, distance ? _depthDistance : _depth, 0, KeepBindings);
            Stats.ShadowDrawCalls++;
        }

        BgfxNative.discard((byte)BgfxNative.DiscardFlags.All);
    }

    // ---- targets ----

    private void EnsureSunTargets(int size, int cascades)
    {
        var layers = global::System.Math.Max(cascades, 2); // a single layer would not be an array texture
        if (_sunArray.Valid && _sunSize == size && _sunLayers == layers)
        {
            return;
        }

        DisposeSun();
        _sunSize = size;
        _sunLayers = layers;
        _sunArray = BgfxNative.create_texture_2d((ushort)size, (ushort)size, false, (ushort)layers, BgfxNative.TextureFormat.D32F, ShadowSampling, null, 0);
        for (var c = 0; c < cascades && _sunArray.Valid; c++)
        {
            _sunFrameBuffers[c] = FrameBufferAllowed() ? BgfxHandles.FrameBuffer(_sunArray, (ushort)c, 0, generateMips: false) : BgfxHandles.NoFrameBuffer;
            if (!_sunFrameBuffers[c].Valid)
            {
                Console.WriteLine($"[Graphics] Universal (Metal): the sun shadow map ({size}, {cascades} cascades) could not be created; no sun shadows");
                DisposeSun();
                return;
            }
        }
    }

    private void EnsureSpotAtlas(int tile)
    {
        if (_spotAtlas.Valid && _spotTile == tile)
        {
            return;
        }

        DisposeSpot();
        _spotTile = tile;
        _spotAtlas = BgfxNative.create_texture_2d((ushort)(tile * ShadowPlanning.AtlasColumns), (ushort)(tile * ShadowPlanning.AtlasRows), false, 1,
            BgfxNative.TextureFormat.D32F, ShadowSampling, null, 0);
        _spotFrameBuffer = _spotAtlas.Valid && FrameBufferAllowed() ? BgfxHandles.FrameBuffer(_spotAtlas) : BgfxHandles.NoFrameBuffer;
        Array.Clear(_spotSignatures);
        if (!_spotFrameBuffer.Valid)
        {
            Console.WriteLine($"[Graphics] Universal (Metal): the spot shadow atlas ({tile}) could not be created; no spot shadows");
            DisposeSpot();
        }
    }

    private bool EnsurePointCube(int slot, int size)
    {
        if (_pointCubes[slot].Valid && _pointSizes[slot] == size)
        {
            return true;
        }

        DisposePoint(slot);
        _pointSizes[slot] = size;
        _pointCubes[slot] = BgfxNative.create_texture_cube((ushort)size, false, 1, BgfxNative.TextureFormat.D32F, ShadowSampling, null, 0);
        for (var face = 0; face < 6 && _pointCubes[slot].Valid; face++)
        {
            _pointFrameBuffers[slot * 6 + face] = FrameBufferAllowed() ? BgfxHandles.FrameBuffer(_pointCubes[slot], (ushort)face, 0, generateMips: false) : BgfxHandles.NoFrameBuffer;
            if (!_pointFrameBuffers[slot * 6 + face].Valid)
            {
                Console.WriteLine($"[Graphics] Universal (Metal): a point shadow cube ({size}) could not be created; that light casts no shadow");
                DisposePoint(slot);
                return false;
            }
        }

        _pointSignatures[slot] = 0;
        return _pointCubes[slot].Valid;
    }

    private void InvalidateShadowCache()
    {
        Array.Clear(_spotSignatures);
        Array.Clear(_pointSignatures);
    }

    private void DisposeSun()
    {
        for (var c = 0; c < _sunFrameBuffers.Length; c++)
        {
            BgfxHandles.Destroy(ref _sunFrameBuffers[c]);
        }

        BgfxHandles.Destroy(ref _sunArray);
        _sunSize = _sunLayers = 0;
    }

    private void DisposeSpot()
    {
        BgfxHandles.Destroy(ref _spotFrameBuffer);
        BgfxHandles.Destroy(ref _spotAtlas);
        _spotTile = 0;
    }

    private void DisposePoint(int slot)
    {
        for (var face = 0; face < 6; face++)
        {
            BgfxHandles.Destroy(ref _pointFrameBuffers[slot * 6 + face]);
        }

        BgfxHandles.Destroy(ref _pointCubes[slot]);
        _pointSizes[slot] = 0;
    }

    private void DisposeShadows()
    {
        DisposeSun();
        DisposeSpot();
        for (var i = 0; i < ShadowPlanning.MaxPointShadows; i++)
        {
            DisposePoint(i);
        }
    }

    private static readonly Matrix4 MirrorY = new(
        1f, 0f, 0f, 0f,
        0f, -1f, 0f, 0f,
        0f, 0f, 1f, 0f,
        0f, 0f, 0f, 1f);
}
