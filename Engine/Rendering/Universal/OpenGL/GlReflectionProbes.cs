using OpenTK.Graphics.OpenGL4;
using Wisko.Engine.Math;
using Wisko.Engine.World;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>One probe the frame wants: where it captures from, its box, and its settings.</summary>
internal readonly record struct ProbeRequest(Part Part, Vector3 Position, Vector3 BoxMin, Vector3 BoxMax, PartReflectionProbe Settings);

/// <summary>
/// The OpenGL reflection probes: per probe a scene cube (linear HDR, with mips) and a prefiltered cube (roughness in
/// the mip levels, as the sky's), captured by the backend face by face. A new or moved probe captures all six faces
/// in one frame; a realtime one refreshes one face per frame afterwards.
/// </summary>
internal sealed class GlReflectionProbes : IDisposable
{
    private readonly Dictionary<Part, Probe> _probes = new(ReferenceEqualityComparer.Instance);
    private int _fbo;
    private int _depth;
    private int _depthSize;

    internal sealed class Probe
    {
        public int SceneCube;
        public int Prefiltered;
        public int Size;
        public int Levels;
        public Vector3 Position;
        public Vector3 BoxMin;
        public Vector3 BoxMax;
        public PartReflectionProbe? Settings;
        public bool Captured;
        public int NextFace;
        public bool Used;

        public float MaxLod => global::System.Math.Max(0, Levels - 1);
    }

    /// <summary>Probes with a capture, for surfaces to use this frame.</summary>
    public IEnumerable<Probe> Ready => _probes.Values.Where(p => p.Captured);

    /// <summary>Faces captured in total (statistics, tests).</summary>
    public int FacesCaptured { get; private set; }

    public long Bytes => _probes.Values.Sum(p => (long)p.Size * p.Size * 6 * 8 * 2);

    /// <summary>
    /// Brings every requested probe up to date: <paramref name="captureFace"/> renders the scene into the bound
    /// framebuffer for (position, face basis, size); the prefilter program fills the roughness levels.
    /// </summary>
    public void Update(IReadOnlyList<ProbeRequest> requests, Action<Vector3, (Vector3 Forward, Vector3 Right, Vector3 Up), int, Part> captureFace,
        GlProgram prefilter, int fullscreenVao)
    {
        foreach (var probe in _probes.Values)
        {
            probe.Used = false;
        }

        foreach (var request in requests)
        {
            var settings = request.Settings;
            if (!_probes.TryGetValue(request.Part, out var probe))
            {
                probe = new Probe();
                _probes[request.Part] = probe;
            }

            probe.Used = true;
            if (probe.Size != settings.Resolution)
            {
                Allocate(probe, settings.Resolution);
            }

            var moved = !probe.Position.Equals(request.Position) || !ReferenceEquals(probe.Settings, settings);
            probe.Position = request.Position;
            probe.BoxMin = request.BoxMin;
            probe.BoxMax = request.BoxMax;
            probe.Settings = settings;
            if (!probe.Captured || moved)
            {
                for (var face = 0; face < 6; face++)
                {
                    Capture(probe, face, request.Part, captureFace);
                }

                Prefilter(probe, prefilter, fullscreenVao);
                probe.Captured = true;
            }
            else if (settings.Realtime)
            {
                Capture(probe, probe.NextFace, request.Part, captureFace);
                probe.NextFace = (probe.NextFace + 1) % 6;
                Prefilter(probe, prefilter, fullscreenVao);
            }
        }

        foreach (var part in _probes.Where(pair => !pair.Value.Used).Select(pair => pair.Key).ToList())
        {
            Delete(_probes[part]);
            _probes.Remove(part);
        }

        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
    }

    /// <summary>The probe whose box holds <paramref name="point"/> (the smallest when boxes overlap), or null.</summary>
    public Probe? Find(Vector3 point)
    {
        Probe? best = null;
        var bestVolume = float.MaxValue;
        foreach (var probe in _probes.Values)
        {
            if (!probe.Captured || point.X < probe.BoxMin.X || point.Y < probe.BoxMin.Y || point.Z < probe.BoxMin.Z
                || point.X > probe.BoxMax.X || point.Y > probe.BoxMax.Y || point.Z > probe.BoxMax.Z)
            {
                continue;
            }

            var size = probe.BoxMax - probe.BoxMin;
            var volume = size.X * size.Y * size.Z;
            if (volume < bestVolume)
            {
                bestVolume = volume;
                best = probe;
            }
        }

        return best;
    }

    private void Capture(Probe probe, int face, Part part, Action<Vector3, (Vector3, Vector3, Vector3), int, Part> captureFace)
    {
        EnsureTargets(probe.Size);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);
        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.TextureCubeMapPositiveX + face, probe.SceneCube, 0);
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, _depth);
        GL.Viewport(0, 0, probe.Size, probe.Size);
        GL.ClearColor(0f, 0f, 0f, 1f);
        GL.ClearStencil(0);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit | ClearBufferMask.StencilBufferBit);
        captureFace(probe.Position, EnvironmentLighting.FaceBasis(face), probe.Size, part);
        FacesCaptured++;
    }

    private void Prefilter(Probe probe, GlProgram prefilter, int fullscreenVao)
    {
        GL.BindTexture(TextureTarget.TextureCubeMap, probe.SceneCube);
        GL.GenerateMipmap(GenerateMipmapTarget.TextureCubeMap);
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);
        GL.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment, RenderbufferTarget.Renderbuffer, 0);
        GL.Disable(EnableCap.DepthTest);
        GL.Disable(EnableCap.Blend);
        GL.Disable(EnableCap.CullFace);
        GL.DepthMask(false);
        GL.BindVertexArray(fullscreenVao);
        prefilter.Use();
        prefilter.Sampler("uSource", 0);
        prefilter.Set("uSourceSize", (float)probe.Size);
        prefilter.Set("uQuadDepth", 0f);
        GL.ActiveTexture(TextureUnit.Texture0);
        GL.BindTexture(TextureTarget.TextureCubeMap, probe.SceneCube);
        for (var level = 0; level < probe.Levels; level++)
        {
            var size = global::System.Math.Max(1, probe.Size >> level);
            GL.Viewport(0, 0, size, size);
            prefilter.Set("uRoughness", probe.Levels > 1 ? level / (float)(probe.Levels - 1) : 0f);
            for (var face = 0; face < 6; face++)
            {
                GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.TextureCubeMapPositiveX + face, probe.Prefiltered, level);
                var (forward, right, up) = EnvironmentLighting.FaceBasis(face);
                prefilter.Set("uFaceForward", forward);
                prefilter.Set("uFaceRight", right);
                prefilter.Set("uFaceUp", up);
                GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
            }
        }

        GL.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, 0, 0);
        GL.DepthMask(true);
        GL.Enable(EnableCap.DepthTest);
    }

    private void EnsureTargets(int size)
    {
        if (_fbo == 0)
        {
            _fbo = GL.GenFramebuffer();
        }

        if (_depthSize != size)
        {
            if (_depth != 0)
            {
                GL.DeleteRenderbuffer(_depth);
            }

            _depth = GL.GenRenderbuffer();
            GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _depth);
            GL.RenderbufferStorage(RenderbufferTarget.Renderbuffer, RenderbufferStorage.Depth24Stencil8, size, size);
            GL.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0);
            _depthSize = size;
        }
    }

    private static void Allocate(Probe probe, int size)
    {
        Delete(probe);
        probe.Size = size;
        probe.Levels = global::System.Math.Clamp((int)MathF.Log2(size) - 1, 1, 6);
        probe.SceneCube = EnvironmentLighting.Cube(size, mipmapped: true, levels: (int)MathF.Log2(size) + 1);
        probe.Prefiltered = EnvironmentLighting.Cube(size, mipmapped: true, levels: probe.Levels);
        probe.Captured = false;
    }

    private static void Delete(Probe probe)
    {
        if (probe.SceneCube != 0)
        {
            GL.DeleteTexture(probe.SceneCube);
            probe.SceneCube = 0;
        }

        if (probe.Prefiltered != 0)
        {
            GL.DeleteTexture(probe.Prefiltered);
            probe.Prefiltered = 0;
        }

        probe.Size = 0;
    }

    public void Clear()
    {
        foreach (var probe in _probes.Values)
        {
            Delete(probe);
        }

        _probes.Clear();
    }

    public void Dispose()
    {
        Clear();
        if (_fbo != 0)
        {
            GL.DeleteFramebuffer(_fbo);
            _fbo = 0;
        }

        if (_depth != 0)
        {
            GL.DeleteRenderbuffer(_depth);
            _depth = 0;
        }
    }
}
