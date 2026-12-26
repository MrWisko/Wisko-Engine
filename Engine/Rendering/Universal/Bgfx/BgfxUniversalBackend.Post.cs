using Wisko.Engine.Math;
using BgfxNative = global::Bgfx.bgfx;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>
/// Post-processing on Metal, as the OpenGL backend does it: screen-space ambient occlusion from the prepass depth (then an
/// edge-aware blur at full size), the bloom chain (prefilter + downsamples, then additive upsamples), and FXAA on the
/// final 8-bit image. Each pass is a view of its own, ordered before the window's.
/// </summary>
internal sealed unsafe partial class BgfxUniversalBackend
{
    private BgfxNative.ProgramHandle _bloomProgram, _ssaoProgram, _ssaoBlurProgram, _fxaaProgram;
    private readonly float[] _kernel = new float[SsaoKernel.Samples * 3];
    private readonly float[] _kernel4 = new float[SsaoKernel.Samples * 4];

    private const ulong BlendAdd = (ulong)BgfxNative.StateFlags.BlendOne | ((ulong)BgfxNative.StateFlags.BlendOne << 4)
        | (((ulong)BgfxNative.StateFlags.BlendOne | ((ulong)BgfxNative.StateFlags.BlendOne << 4)) << 8);

    private void CreatePostPrograms()
    {
        _bloomProgram = Program("vs_u_fullscreen", "fs_u_bloom");
        _ssaoProgram = Program("vs_u_fullscreen", "fs_u_ssao");
        _ssaoBlurProgram = Program("vs_u_fullscreen", "fs_u_ssao_blur");
        _fxaaProgram = Program("vs_u_fullscreen", "fs_u_fxaa");
        SsaoKernel.Build(_kernel);
        for (var i = 0; i < SsaoKernel.Samples; i++)
        {
            _kernel4[i * 4] = _kernel[i * 3];
            _kernel4[i * 4 + 1] = _kernel[i * 3 + 1];
            _kernel4[i * 4 + 2] = _kernel[i * 3 + 2];
        }
    }

    // Ambient occlusion from the prepass depth into the AO image, then blurred into the full-size one (ssao.frag and
    // ssao_blur.frag; the camera's OpenGL projection rebuilds view positions from OpenGL-style depth).
    private void RenderAmbientOcclusion(in ViewSetup view)
    {
        var t = _targets;
        var aoView = TakeView("U ambient occlusion");
        BgfxNative.set_view_frame_buffer(aoView, t.AoFrameBuffer);
        BgfxNative.set_view_rect(aoView, 0, 0, (ushort)t.AoWidth, (ushort)t.AoHeight, 0f, 1f);
        BgfxNative.set_view_clear(aoView, (ushort)BgfxNative.ClearFlags.None, 0, 1f, 0);
        BgfxNative.touch(aoView);
        var projection = view.Projection;
        fixed (float* m = _mat)
        {
            WriteColumnMajor(projection, m);
            BgfxNative.set_uniform(_uniforms[(int)BgfxUniversalUniform.u_aoProjection], m, 1);
            WriteColumnMajor(Invert(projection), m);
            BgfxNative.set_uniform(_uniforms[(int)BgfxUniversalUniform.u_aoInverseProjection], m, 1);
        }

        Vec4(0, _plan.Settings.AmbientOcclusionRadius, _plan.Settings.AmbientOcclusionIntensity, _plan.Quality.AmbientOcclusionSamples, 1.6f);
        Vec4(1, 1f / t.Width, 1f / t.Height, t.AoHeight, 0f);
        Vec4(2, 0f, 0f, 1f, 1f);
        SetVec4s(BgfxUniversalUniform.u_ao, 3);
        SetVec4s(BgfxUniversalUniform.u_kernel, _kernel4, SsaoKernel.Samples);
        SetTexture(0, BgfxUniversalUniform.s_depth, t.PrepassDepth, uint.MaxValue);
        Fullscreen(aoView, _ssaoProgram, WriteColor, depth: 0f);

        var blurView = TakeView("U ambient occlusion blur");
        BgfxNative.set_view_frame_buffer(blurView, t.AoBlurFrameBuffer);
        BgfxNative.set_view_rect(blurView, 0, 0, (ushort)t.Width, (ushort)t.Height, 0f, 1f);
        BgfxNative.set_view_clear(blurView, (ushort)BgfxNative.ClearFlags.None, 0, 1f, 0);
        BgfxNative.touch(blurView);
        Vec4(0, 1f / t.AoWidth, 1f / t.AoHeight, view.Near, view.Far);
        Vec4(1, 0f, 0f, 1f, 1f);
        SetVec4s(BgfxUniversalUniform.u_aoBlur, 2);
        SetTexture(0, BgfxUniversalUniform.s_source, t.Ao, uint.MaxValue);
        SetTexture(1, BgfxUniversalUniform.s_depth, t.PrepassDepth, uint.MaxValue);
        Fullscreen(blurView, _ssaoBlurProgram, WriteColor, depth: 0f);
        BgfxNative.discard((byte)BgfxNative.DiscardFlags.All);
        Stats.PostPasses += 2;
    }

    // The bloom chain: down (prefilter into level 0 at half size, then halving), then up (each level adds the blurred
    // smaller one, ending at level 0), as RenderBloom on OpenGL.
    private void RenderBloom()
    {
        var levels = _targets.Bloom;
        var (knee, radius) = _plan.BloomShape;
        for (var level = 0; level < levels.Count; level++)
        {
            var (fb, _, w, h) = levels[level];
            var source = level == 0 ? _targets.Color : levels[level - 1].Texture;
            var (sw, sh) = level == 0 ? (_targets.Width, _targets.Height) : (levels[level - 1].Width, levels[level - 1].Height);
            var view = TakeView("U bloom down");
            BgfxNative.set_view_frame_buffer(view, fb);
            BgfxNative.set_view_rect(view, 0, 0, (ushort)w, (ushort)h, 0f, 1f);
            BgfxNative.set_view_clear(view, (ushort)BgfxNative.ClearFlags.None, 0, 1f, 0);
            Vec4(0, level == 0 ? 0f : 1f, 1f / sw, 1f / sh, 0f);
            Vec4(1, _plan.Settings.BloomThreshold, knee, 64f, radius);
            SetVec4s(BgfxUniversalUniform.u_bloom, 2);
            SetTexture(0, BgfxUniversalUniform.s_source, source, uint.MaxValue);
            Fullscreen(view, _bloomProgram, WriteColor, depth: 0f);
            Stats.PostPasses++;
        }

        for (var level = levels.Count - 1; level > 0; level--)
        {
            var (fb, _, w, h) = levels[level - 1];
            var (_, source, sw, sh) = levels[level];
            var view = TakeView("U bloom up");
            BgfxNative.set_view_frame_buffer(view, fb);
            BgfxNative.set_view_rect(view, 0, 0, (ushort)w, (ushort)h, 0f, 1f);
            BgfxNative.set_view_clear(view, (ushort)BgfxNative.ClearFlags.None, 0, 1f, 0);
            Vec4(0, 2f, 1f / sw, 1f / sh, 0f);
            Vec4(1, _plan.Settings.BloomThreshold, knee, 64f, radius);
            SetVec4s(BgfxUniversalUniform.u_bloom, 2);
            SetTexture(0, BgfxUniversalUniform.s_source, source, uint.MaxValue);
            Fullscreen(view, _bloomProgram, WriteColor | BlendAdd, depth: 0f);
            Stats.PostPasses++;
        }

        BgfxNative.discard((byte)BgfxNative.DiscardFlags.All);
    }

    // The composite (and FXAA after it) into the window: with FXAA, the composite goes into an 8-bit window-size image
    // first and FXAA reads it, as on OpenGL (while a resize settles, that image keeps its size and is scaled).
    private void Composite()
    {
        var bloomOn = _plan.BloomLevels > 0 && _targets.Bloom.Count > 0;
        SetOutputUniforms();
        Vec4(0, bloomOn ? 1f : 0f, _plan.Settings.BloomIntensity, _plan.Settings.VignetteEnabled ? _plan.Settings.VignetteIntensity : 0f, 0.5f);
        Vec4(1, 0f, 0f, 1f, 1f);
        SetVec4s(BgfxUniversalUniform.u_composite, 2);
        SetTexture(0, BgfxUniversalUniform.s_scene, _targets.Color, (uint)(BgfxNative.SamplerFlags.UClamp | BgfxNative.SamplerFlags.VClamp));
        SetTexture(1, BgfxUniversalUniform.s_bloom, bloomOn ? _targets.Bloom[0].Texture : _white!.Handle, uint.MaxValue);
        if (!_plan.Fxaa)
        {
            Fullscreen(WindowView, _composite, WriteColor, depth: 0f);
            Stats.PostPasses++;
            return;
        }

        var ldr = TakeView("U composite (for FXAA)");
        BgfxNative.set_view_frame_buffer(ldr, _targets.LdrFrameBuffer);
        BgfxNative.set_view_rect(ldr, 0, 0, (ushort)_targets.OutputWidth, (ushort)_targets.OutputHeight, 0f, 1f);
        BgfxNative.set_view_clear(ldr, (ushort)BgfxNative.ClearFlags.None, 0, 1f, 0);
        Fullscreen(ldr, _composite, WriteColor, depth: 0f);
        SetVec4(BgfxUniversalUniform.u_fxaa, 1f / _targets.OutputWidth, 1f / _targets.OutputHeight, 0f, 0f);
        SetTexture(0, BgfxUniversalUniform.s_source, _targets.Ldr, (uint)(BgfxNative.SamplerFlags.UClamp | BgfxNative.SamplerFlags.VClamp));
        Fullscreen(WindowView, _fxaaProgram, WriteColor, depth: 0f);
        Stats.PostPasses += 2;
    }

    private static Matrix4 Invert(in Matrix4 p)
    {
        var m = new System.Numerics.Matrix4x4(
            p.M11, p.M12, p.M13, p.M14,
            p.M21, p.M22, p.M23, p.M24,
            p.M31, p.M32, p.M33, p.M34,
            p.M41, p.M42, p.M43, p.M44);
        if (!System.Numerics.Matrix4x4.Invert(m, out var inv))
        {
            return Matrix4.Identity;
        }

        return new Matrix4(
            inv.M11, inv.M12, inv.M13, inv.M14,
            inv.M21, inv.M22, inv.M23, inv.M24,
            inv.M31, inv.M32, inv.M33, inv.M34,
            inv.M41, inv.M42, inv.M43, inv.M44);
    }
}
