using Wisko.Engine.Gameplay;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering.Universal;
using Wisko.Engine.Text;
using Wisko.Engine.World;

namespace Wisko.Engine.Rendering;

// World-space 2D and particles for the Universal renderer: each frame, the Parts shown as
// sprites or text and the scripts' particles become textured quads in one batch (UniversalFrame.Sprites).
public sealed partial class Renderer
{
    private const int MaxSpriteQuads = 80_000;
    private const int TextPixelHeight = 64;

    private readonly Dictionary<Part, TextTexture> _textTextures = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Part> _textSeen = new(ReferenceEqualityComparer.Instance);

    private sealed record TextTexture(string Key, IUniversalTexture? Texture, float Aspect);

    // Canvas2D: each canvas's uploaded picture and the canvas version it shows.
    private readonly Dictionary<Part, (IUniversalTexture Texture, Wisko.Engine.Graphics.Canvas2D Canvas, int Version)> _canvasTextures = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Part> _canvasSeen = new(ReferenceEqualityComparer.Instance);
    private IUniversalTexture? _canvasPlaceholder;

    // The picture a canvas sprite shows: what scripts drew (re-uploaded when it changed), or, before anything is drawn,
    // a faint checkerboard so the developer sees where it is.
    private IUniversalTexture? CanvasTextureOf(UniversalRenderer universal, Part part)
    {
        _canvasSeen.Add(part);
        if (part.CanvasImage is not { } canvas)
        {
            if (_canvasTextures.Remove(part, out var stale))
            {
                stale.Texture.Dispose();
            }

            return _playMode.IsPlaying ? null : _canvasPlaceholder ??= universal.CreateTexture(CanvasPlaceholderImage());
        }

        if (_canvasTextures.TryGetValue(part, out var cached) && ReferenceEquals(cached.Canvas, canvas) && cached.Version == canvas.Version)
        {
            return cached.Texture;
        }

        cached.Texture?.Dispose();
        var texture = universal.CreateTexture(canvas.ToImage());
        _canvasTextures[part] = (texture, canvas, canvas.Version);
        return texture;
    }

    private static Wisko.Engine.Graphics.TextureImage CanvasPlaceholderImage()
    {
        const int n = 32;
        var rgba = new byte[n * n * 4];
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                var i = (y * n + x) * 4;
                var light = ((x / 8) + (y / 8)) % 2 == 0;
                rgba[i] = rgba[i + 1] = rgba[i + 2] = light ? (byte)200 : (byte)150;
                rgba[i + 3] = 110;
            }
        }

        return Wisko.Engine.Graphics.TextureImage.FromRgba(n, n, rgba, out _)!;
    }

    private void ReleaseUnseenCanvasTextures()
    {
        foreach (var part in _canvasTextures.Keys.Where(p => !_canvasSeen.Contains(p)).ToList())
        {
            _canvasTextures[part].Texture.Dispose();
            _canvasTextures.Remove(part);
        }

        _canvasSeen.Clear();
    }

    /// <summary>World-space quads of the last Universal frame (sprites, text, particles; tests).</summary>
    internal int LastSpriteQuads { get; private set; }

    // After BeginFrame: the frame's sprites, text and particles as quads facing this frame's camera.
    private void CollectUniversalSprites()
    {
        if (_universal is not { } universal || _workspace is null)
        {
            return;
        }

        var quads = universal.Sprites;
        var eye = _camera.Position;
        CollectProbes(universal, eye);
        _textSeen.Clear();
        foreach (var part in _workspace.Parts)
        {
            if (part.Sprite is not { } sprite || !part.Visible || quads.Count >= MaxSpriteQuads)
            {
                continue;
            }

            IUniversalTexture? texture;
            var halfHeight = part.Size.Y * 0.5f;
            var halfWidth = part.Size.X * 0.5f;
            if (sprite.IsCanvas)
            {
                texture = CanvasTextureOf(universal, part);
                if (texture is null)
                {
                    continue; // nothing drawn on it yet in Play
                }
            }
            else if (sprite.Text is { Length: > 0 } text)
            {
                var entry = TextTextureOf(universal, part, text, sprite.TextBackground);
                texture = entry.Texture;
                halfWidth = halfHeight * entry.Aspect;
            }
            else
            {
                texture = sprite.Texture is { } path ? universal.SpriteTexture(path) : null;
            }

            var center = part.Position;
            var (right, up) = SpriteAxes(sprite.Facing, part, center, eye);
            var quad = SpriteQuad.Rotated(center, right, up, halfWidth, halfHeight, 0f);
            if (sprite.Text is null && !sprite.IsCanvas && (sprite.Columns > 1 || sprite.Rows > 1))
            {
                quad.SetFrame(sprite.Columns, sprite.Rows, sprite.FrameAt(SpriteClock));
            }

            quad.Texture = texture;
            quad.R = part.Color.X;
            quad.G = part.Color.Y;
            quad.Bl = part.Color.Z;
            quad.Alpha = sprite.Opacity;
            quad.Additive = sprite.Additive;
            quad.Lit = sprite.Lit;
            quad.SortKey = DistanceSquared(center, eye);
            quads.Add(quad);
        }

        ReleaseUnseenTextTextures();
        ReleaseUnseenCanvasTextures();
        if (PlayGameplay is { } gameplay)
        {
            ClearParticlePreview();
            CollectParticleQuads(universal, gameplay.Particles, quads, eye);
        }
        else if (StepParticlePreview(eye))
        {
            CollectParticleQuads(universal, _previewParticles, quads, eye);
        }

        LastSpriteQuads = quads.Count;
    }

    // Seconds for sprite animation (the editor's clock: sprites animate in Edit Mode and Play alike).
    private double SpriteClock => _editorClock;

    private (Vector3 Right, Vector3 Up) SpriteAxes(SpriteFacing facing, Part part, Vector3 center, Vector3 eye)
    {
        switch (facing)
        {
            case SpriteFacing.Fixed:
            {
                var r = Matrix4.CreateRotationEuler(part.Rotation);
                return (new Vector3(r.M11, r.M21, r.M31), new Vector3(r.M12, r.M22, r.M32));
            }

            case SpriteFacing.Upright:
            {
                var up = new Vector3(0f, 1f, 0f);
                var toCamera = eye - center;
                var right = Vector3.Cross(up, new Vector3(toCamera.X, 0f, toCamera.Z));
                return right.Length > 1e-5f ? (right.Normalized(), up) : (_camera.Right, up);
            }

            default:
                return (_camera.Right, _camera.Up);
        }
    }

    private TextTexture TextTextureOf(UniversalRenderer universal, Part part, string text, bool background)
    {
        _textSeen.Add(part);
        var key = (background ? "1" : "0") + text;
        if (_textTextures.TryGetValue(part, out var cached) && cached.Key == key)
        {
            return cached;
        }

        cached?.Texture?.Dispose();
        var image = TextRaster.Render(text, TextPixelHeight, background);
        var entry = new TextTexture(key, image is null ? null : universal.CreateTexture(image), image is null ? 1f : image.Width / (float)image.Height);
        _textTextures[part] = entry;
        return entry;
    }

    private void ReleaseUnseenTextTextures()
    {
        if (_textTextures.Count == _textSeen.Count)
        {
            return;
        }

        foreach (var part in _textTextures.Keys.Where(p => !_textSeen.Contains(p)).ToList())
        {
            _textTextures[part].Texture?.Dispose();
            _textTextures.Remove(part);
        }
    }

    // A new project, or the renderer going away: every text image goes.
    private void ReleaseTextTextures()
    {
        foreach (var entry in _textTextures.Values)
        {
            entry.Texture?.Dispose();
        }

        _textTextures.Clear();
        foreach (var entry in _canvasTextures.Values)
        {
            entry.Texture.Dispose();
        }

        _canvasTextures.Clear();
        _canvasPlaceholder?.Dispose();
        _canvasPlaceholder = null;
    }

    private void CollectParticleQuads(UniversalRenderer universal, ParticleSystem particles, List<SpriteQuad> quads, Vector3 eye)
    {
        var right = _camera.Right;
        var up = _camera.Up;
        foreach (var emitter in particles.Emitters)
        {
            var texture = emitter.Texture is { } path ? universal.SpriteTexture(path) : null;
            var atlas = emitter.Columns > 1 || emitter.Rows > 1;
            var frames = emitter.Columns * emitter.Rows;
            var positions = emitter.Positions;
            var velocities = emitter.Velocities;
            var ages = emitter.Ages;
            var lifetimes = emitter.Lifetimes;
            var rotations = emitter.Rotations;
            var particleFrames = emitter.Frames;
            for (var i = 0; i < positions.Length && quads.Count < MaxSpriteQuads; i++)
            {
                var life = lifetimes[i] > 0f ? ages[i] / lifetimes[i] : 0f;
                var (color, alpha, sizeScale) = emitter.AppearanceAt(life);
                var half = emitter.Size * 0.5f * sizeScale;
                if (alpha <= 0f || half <= 0f)
                {
                    continue;
                }

                var p = positions[i];
                SpriteQuad quad;
                if (emitter.Length > 0f)
                {
                    // A streak along its motion: the head (A, B) at the particle, the tail (C, D) behind it, fading.
                    var v = velocities[i];
                    var speed = v.Length;
                    var axis = speed > 1e-4f ? v / speed : new Vector3(0f, -1f, 0f);
                    var tail = p - axis * emitter.Length * sizeScale;
                    var side = Vector3.Cross(axis, p - eye);
                    var sideLength = side.Length;
                    side = sideLength > 1e-5f ? side * (half / sideLength) : right * half;
                    quad = new SpriteQuad
                    {
                        A = p - side, B = p + side, C = tail + side, D = tail - side,
                        U0 = 0f, V0 = 1f, U1 = 1f, V1 = 0f, TopAlpha = emitter.TrailFade
                    };
                }
                else
                {
                    quad = SpriteQuad.Rotated(p, right, up, half, half, rotations[i]);
                }

                if (atlas)
                {
                    var frame = emitter.FrameMode switch
                    {
                        ParticleFrameMode.Random => particleFrames[i] % frames,
                        ParticleFrameMode.Fixed => emitter.Frame,
                        _ => global::System.Math.Min(frames - 1, (int)(life * frames))
                    };
                    quad.SetFrame(emitter.Columns, emitter.Rows, frame);
                }

                quad.Texture = texture;
                quad.R = color.X;
                quad.G = color.Y;
                quad.Bl = color.Z;
                quad.Alpha = alpha;
                quad.Additive = emitter.Additive;
                quad.Lit = emitter.Lit;
                quad.SortKey = DistanceSquared(p, eye);
                quads.Add(quad);
            }
        }
    }

    private void CollectProbes(UniversalRenderer universal, Vector3 eye)
    {
        var probes = universal.Probes;
        foreach (var part in _workspace!.Parts)
        {
            if (part.ReflectionProbe is not { } settings)
            {
                continue;
            }

            var (min, max) = SceneCollector.TransformBounds(Matrix4.ComposeTrs(part.Position, part.Rotation, part.Size),
                new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f));
            probes.Add(new ProbeRequest(part, part.Position, min, max, settings));
        }

        if (probes.Count > World.PartReflectionProbe.MaxProbes)
        {
            probes.Sort((a, b) => DistanceSquared(a.Position, eye).CompareTo(DistanceSquared(b.Position, eye)));
            probes.RemoveRange(World.PartReflectionProbe.MaxProbes, probes.Count - World.PartReflectionProbe.MaxProbes);
        }

        LastProbeCount = probes.Count;
    }

    /// <summary>Reflection probes in the last Universal frame (tests).</summary>
    internal int LastProbeCount { get; private set; }

    private static float DistanceSquared(Vector3 a, Vector3 b)
    {
        var d = a - b;
        return d.X * d.X + d.Y * d.Y + d.Z * d.Z;
    }
}
