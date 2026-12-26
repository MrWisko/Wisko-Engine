using System.Globalization;
using Wisko.Engine.Gameplay;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering.Universal;
using Wisko.Engine.Text;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Wisko 1.0.0, M2 world-space 2D and M9 particles, without a GPU: atlas frames and sprite animation, Part.Sprite
/// (sanitising, Scene.json), Text2D rasterisation, particle appearance over life (colour, alpha, size keys, spin), and
/// Lua (object.Sprite, AddSprite, the emitter's new members and curves, refusals).
/// </summary>
internal static class Wisko100SpriteChecks
{
    public static void Data(TestReport report)
    {
        var quad = SpriteQuad.Rotated(Vector3.Zero, new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f), 1f, 2f, 0f);
        report.Check("M2 sprite quad: corners around the centre (width 2, height 4), whole image, bottom-left V=1",
            quad.A.Equals(new Vector3(-1f, -2f, 0f)) && quad.C.Equals(new Vector3(1f, 2f, 0f)) && quad is { U0: 0f, V0: 1f, U1: 1f, V1: 0f });
        quad.SetFrame(4, 2, 5);
        report.Check("M2 atlas: frame 5 of a 4 × 2 atlas is column 1 of the bottom row",
            quad is { U0: 0.25f, U1: 0.5f, V0: 1f, V1: 0.5f }, $"{quad.U0} {quad.U1} {quad.V0} {quad.V1}");
        var turned = SpriteQuad.Rotated(Vector3.Zero, new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f), 1f, 1f, MathF.PI / 2f);
        report.Check("M9 rotation: a quarter turn puts the bottom-left corner at the bottom-right",
            (turned.A - new Vector3(1f, -1f, 0f)).Length < 1e-5f, turned.A.ToString());

        var walk = new PartSprite { Columns = 4, Rows = 2, Frame = 2, LastFrame = 5, Fps = 10f };
        report.Check("M2 animation: frames 2..5 at 10 fps loop (t 0 → 2, 0.35 s → 5, 0.4 s → 2)",
            walk.FrameAt(0) == 2 && walk.FrameAt(0.35) == 5 && walk.FrameAt(0.4) == 2);
        report.Check("M2 animation: without Loop it holds the last frame", (walk with { Loop = false }).FrameAt(10) == 5);
        report.Check("M2 animation: LastFrame 0 means the atlas's last frame", (walk with { LastFrame = 0 }).FrameAt(0.55) == 7);
        var clean = new PartSprite { Columns = 0, Rows = 999, Frame = 10_000, Opacity = float.NaN, Fps = 1e9f, Facing = (SpriteFacing)42, Text = new string('x', 900) }.Sanitized();
        report.Check("M2 sprite: sanitising clamps the atlas, frame, opacity, fps, facing and text length",
            clean is { Columns: 1, Rows: 64, Frame: 63, Opacity: 1f, Fps: 120f, Facing: SpriteFacing.Billboard } && clean.Text!.Length == PartSprite.MaxTextLength);

        var part = new Part("Sign", Vector3.Zero, new Vector3(2f, 1f, 0.1f), new Vector3(1f, 1f, 1f), anchored: true)
        {
            Sprite = new PartSprite { Text = "Shop", TextBackground = true, Facing = SpriteFacing.Upright }
        };
        var json = SceneFile.ToJson([part]);
        var plain = SceneFile.ToJson([new Part("P", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true)]);
        var dir = Path.Combine(Path.GetTempPath(), "wisko-m2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var workspace = new Workspace();
            workspace.AddPart(part);
            var path = Path.Combine(dir, "Scene.json");
            SceneFile.TrySave(workspace, path, out _);
            SceneFile.TryLoad(path, out var parts, out var error);
            report.Check("M2 save: a sprite survives save and load; a Part without one writes no Sprite key; defaults are omitted",
                parts.FirstOrDefault()?.Sprite == part.Sprite && !plain.Contains("Sprite", StringComparison.Ordinal)
                && json.Contains("Upright", StringComparison.Ordinal) && !json.Contains("Columns", StringComparison.Ordinal), error);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        var image = TextRaster.Render("Shop", 64, background: false);
        var inked = image is null ? 0 : Enumerable.Range(0, image.Width * image.Height).Count(i => image.Pixels[i * 4 + 3] > 128);
        var aspect = TextRaster.Aspect("Shop", 64, background: false);
        report.Check("M2 Text2D: text renders into an image with ink (wider than high), and its aspect matches the image",
            image is not null && image.Width > image.Height && inked > 200 && MathF.Abs(aspect - image.Width / (float)image.Height) < 0.05f,
            image is null ? "no image" : $"{image.Width}x{image.Height}, {inked} inked pixels, aspect {aspect:0.00}");
        var lines = TextRaster.Render("A\nB", 64, background: true)!;
        report.Check("M2 Text2D: two lines are taller than one, and the background panel is opaque at the corner",
            lines.Height > image!.Height && lines.Pixels[3] >= 200);
        report.Check("M2 Text2D: empty text gives no image", TextRaster.Render(string.Empty, 64, false) is null);
    }

    public static void ParticleAppearance(TestReport report)
    {
        var system = new ParticleSystem();
        var emitter = system.Create()!;
        emitter.Color = new Vector3(1f, 1f, 1f);
        report.Check("M9 particles: without keys a particle keeps its colour, opacity and size", emitter.AppearanceAt(0.7f).Color.Equals(new Vector3(1f, 1f, 1f))
            && emitter.AppearanceAt(0.7f).Alpha == 1f && emitter.AppearanceAt(0.7f).Size == 1f);
        emitter.ColorOverLife = [(0f, new Vector3(1f, 1f, 0f)), (1f, new Vector3(1f, 0f, 0f))];
        emitter.AlphaOverLife = [(0f, 0f), (0.2f, 1f), (1f, 0f)];
        emitter.SizeOverLife = [(0f, 0.5f), (1f, 2f)];
        var (color, alpha, size) = emitter.AppearanceAt(0.5f);
        report.Check("M9 over life: colour, alpha and size follow their keys (life 0.5: orange, alpha 0.625, size 1.25)",
            MathF.Abs(color.Y - 0.5f) < 1e-5f && MathF.Abs(alpha - 0.625f) < 1e-5f && MathF.Abs(size - 1.25f) < 1e-5f,
            string.Create(CultureInfo.InvariantCulture, $"{color} {alpha} {size}"));
        report.Check("M9 over life: before the first key and after the last, the end values hold",
            emitter.AppearanceAt(-1f).Alpha == 0f && emitter.AppearanceAt(2f).Size == 2f);

        emitter.Spin = 90f;
        emitter.RandomRotation = true;
        emitter.Burst(200, Vector3.Zero);
        var before = emitter.Rotations.ToArray();
        emitter.Step(0.5f, Vector3.Zero, Vector3.Zero, 0);
        var after = emitter.Rotations.ToArray();
        var maxTurn = before.Zip(after).Max(p => MathF.Abs(p.Second - p.First));
        report.Check("M9 spin: particles start at random angles and turn at most Spin (90°/s × 0.5 s = 0.785 rad)",
            before.Distinct().Count() > 150 && maxTurn > 0.3f && maxTurn <= 0.786f, string.Create(CultureInfo.InvariantCulture, $"max turn {maxTurn:0.000}"));
    }

    private const string Probe = """
        function Start()
          local sign = Scene.Find("Sign")
          chk("not_a_sprite", sign.Sprite == nil)
          local s = sign:AddSprite({ Text = "Shop", Facing = "upright", TextBackground = true })
          chk("addsprite", s ~= nil and sign.Sprite.Text == "Shop" and s.Facing == "Upright" and s.TextBackground == true)
          s.Texture = "Assets/Textures/walk.png"
          s.Text = nil
          s.Columns = 4
          s.Rows = 2
          s.Fps = 12
          chk("sprite_values", s.Texture == "Assets/Textures/walk.png" and s.Text == nil and s.Columns == 4 and s.Fps == 12)
          chk("sprite_bad_texture", not pcall(function() s.Texture = "../x.png" end) and not pcall(function() s.Texture = "a.wav" end))
          chk("sprite_bad_facing", not pcall(function() s.Facing = "Sideways" end))
          chk("sprite_bad_member", not pcall(function() return s.Wobble end))
          chk("sprite_not_replaceable", not pcall(function() sign.Sprite = {} end))
          s.Opacity = 5
          chk("sprite_clamped", s.Opacity == 1)
          sign:RemoveSprite()
          chk("removesprite", sign.Sprite == nil)

          local e = Particles.CreateEmitter({ Texture = "Assets/Textures/smoke.png", Columns = 4, Rows = 4, FrameMode = "random",
            Additive = true, Lit = false, Spin = 45, RandomRotation = true, TrailFade = 0.2,
            ColorOverLife = { { 0, "#FFFF00" }, { 1, "#FF0000" } }, AlphaOverLife = { { 0, 1 }, { 1, 0 } }, SizeOverLife = { { 0, 1 }, { 1, 3 } } })
          chk("emitter_options", e.Texture == "Assets/Textures/smoke.png" and e.Columns == 4 and e.FrameMode == "Random" and e.Additive == true
            and e.Lit == false and e.Spin == 45 and e.RandomRotation == true and math.abs(e.TrailFade - 0.2) < 1e-6)
          local colors = e.ColorOverLife
          chk("emitter_curve_read", #colors == 2 and colors[2][2] == "#FF0000" and e.SizeOverLife[2][2] == 3)
          e.AlphaOverLife = nil
          chk("emitter_curve_cleared", #e.AlphaOverLife == 0)
          chk("emitter_bad_curve", not pcall(function() e.SizeOverLife = { { 0.5, 1 }, { 0.2, 2 } } end)
            and not pcall(function() e.SizeOverLife = { { 2, 1 } } end) and not pcall(function() e.ColorOverLife = { { 0, "nope" } } end))
          chk("emitter_bad_texture", not pcall(function() e.Texture = "C:/x.png" end))
          chk("emitter_bad_mode", not pcall(function() e.FrameMode = "Sometimes" end))
          e.Texture = nil
          chk("emitter_texture_cleared", e.Texture == nil)
        end
        """;

    private static readonly string[] Expected =
    [
        "not_a_sprite", "addsprite", "sprite_values", "sprite_bad_texture", "sprite_bad_facing", "sprite_bad_member", "sprite_not_replaceable",
        "sprite_clamped", "removesprite", "emitter_options", "emitter_curve_read", "emitter_curve_cleared", "emitter_bad_curve",
        "emitter_bad_texture", "emitter_bad_mode", "emitter_texture_cleared"
    ];

    public static void Lua(TestReport report, string dir)
    {
        var root = GameplayV5Checks.Project(dir, ("ProbeSprites", Probe));
        var workspace = new Workspace();
        var sign = GameplayV5Checks.Add(workspace, "Sign", new Vector3(0f, 3f, 0f), new Vector3(2f, 1f, 0.1f), true);
        GameplayV5Checks.AddProbe(workspace, "ProbeSprites");
        var session = GameplayV5Checks.Begin(root, workspace);
        GameplayV5Checks.Run(session, 2);
        AssertLuaChecks(report, "M2/M9 Lua", session.Log, Expected);
        AssertNoFaults(report, "M2/M9 Lua", session.Faults);
        GameplayV5Checks.End(session, workspace);
        report.Check("M2/M9 Lua: Stop restores the scene (the sign is not a sprite)", sign.Sprite is null);
    }
}
