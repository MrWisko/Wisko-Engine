using Wisko.Engine.Atmosphere;
using Wisko.Engine.Editor;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.Platform;
using Wisko.Engine.Rendering;
using Wisko.Engine.UI;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Wisko 1.0.0 follow-up (owner request): Canvas2D (drawing, Scene.json, Lua) and the exclusive/borderless fullscreen
/// preference (saving, the mode list, the Rendering tab rows). The window side is in the GUI suite.
/// </summary>
internal static class Wisko100CanvasChecks
{
    public static void Drawing(TestReport report)
    {
        var c = new Canvas2D(32, 16);
        report.Check("Canvas2D: a new canvas is transparent, sized as asked", c is { Width: 32, Height: 16 } && c.Pixels.All(b => b == 0));
        report.Check("Canvas2D: colours parse as #RRGGBB / #RRGGBBAA and other text is refused",
            Canvas2D.TryParseColor("#FF8000", out var orange) && orange == (255, 128, 0, 255)
            && Canvas2D.TryParseColor("10203040", out var withAlpha) && withAlpha == (16, 32, 48, 64)
            && !Canvas2D.TryParseColor("red", out _) && !Canvas2D.TryParseColor("#12345", out _));
        var version = c.Version;
        c.Clear((0, 0, 255, 255));
        c.FillRect(4, 4, 3, 2, (255, 0, 0, 255));
        report.Check("Canvas2D: FillRect covers exactly its pixels; every edit changes the version",
            c.GetPixel(4, 4) == (255, 0, 0, 255) && c.GetPixel(6, 5) == (255, 0, 0, 255) && c.GetPixel(7, 4) == (0, 0, 255, 255)
            && c.GetPixel(4, 6) == (0, 0, 255, 255) && c.Version > version);
        c.FillRect(10, 10, 1, 1, (255, 0, 0, 128));
        var blended = c.GetPixel(10, 10);
        report.Check("Canvas2D: a half-transparent colour blends over what is there (source over)",
            blended.A == 255 && blended.R is >= 125 and <= 130 && blended.B is >= 125 and <= 130, blended.ToString());
        c.Clear((0, 0, 0, 0));
        c.Circle(16, 8, 5, (0, 255, 0, 255), filled: true, 1f);
        report.Check("Canvas2D: FillCircle fills the centre and leaves the corners",
            c.GetPixel(16, 8) == (0, 255, 0, 255) && c.GetPixel(0, 0).A == 0 && c.GetPixel(16, 4) == (0, 255, 0, 255) && c.GetPixel(16, 1).A == 0);
        c.Clear((0, 0, 0, 0));
        c.Circle(16, 8, 6, (0, 255, 0, 255), filled: false, 1f);
        report.Check("Canvas2D: DrawCircle draws a ring (centre empty, the rim drawn)", c.GetPixel(16, 8).A == 0 && c.GetPixel(22, 8).A > 0);
        c.Clear((0, 0, 0, 0));
        c.DrawLine(0, 8.5f, 31, 8.5f, (255, 255, 255, 255), 1f);
        report.Check("Canvas2D: DrawLine draws along its path (anti-aliased) and not far from it",
            c.GetPixel(0, 8).A == 255 && c.GetPixel(15, 8).A == 255 && c.GetPixel(15, 3).A == 0);
        c.Clear((0, 0, 0, 0));
        c.DrawRect(2, 2, 10, 8, (255, 255, 0, 255), 1f);
        report.Check("Canvas2D: DrawRect draws the outline only", c.GetPixel(2, 2).A == 255 && c.GetPixel(11, 9).A == 255 && c.GetPixel(6, 5).A == 0);
        var text = new Canvas2D(128, 32);
        text.DrawText("Wisko", 2, 2, 20, (255, 200, 0, 255));
        var covered = 0;
        var tinted = true;
        for (var i = 0; i < text.Pixels.Length; i += 4)
        {
            if (text.Pixels[i + 3] > 200)
            {
                covered++;
                tinted &= text.Pixels[i] == 255 && text.Pixels[i + 1] == 200 && text.Pixels[i + 2] == 0;
            }
        }

        report.Check("Canvas2D: DrawText writes the text's glyphs in the colour asked", covered > 60 && tinted, $"{covered} solid pixels");
        c.SetPixel(-1, 0, (255, 255, 255, 255));
        c.SetPixel(32, 16, (255, 255, 255, 255));
        c.FillRect(-50, -50, 10, 10, (255, 255, 255, 255));
        report.Check("Canvas2D: drawing outside the canvas is ignored (no exception)", c.GetPixel(0, 0).A == 0);
        var dir = Path.Combine(Path.GetTempPath(), "wisko-canvas-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var png = Path.Combine(dir, "two.png");
            File.WriteAllBytes(png, PngEncoder.EncodeRgba([10, 20, 30, 255, 10, 20, 30, 255, 200, 0, 0, 255, 200, 0, 0, 255], 2, 2));
            var image = new Canvas2D(16, 16);
            var drawn = image.DrawImage(png, "two.png", 0, 0, 8, 8, out var error);
            report.Check("Canvas2D: DrawImage scales a picture into the rectangle",
                drawn && image.GetPixel(1, 1) == (10, 20, 30, 255) && image.GetPixel(6, 6) == (200, 0, 0, 255) && image.GetPixel(9, 9).A == 0, error);
            var own = new Canvas2D(16, 16);
            own.DrawImage(png, "two.png", 3, 3, 0, 0, out _);
            report.Check("Canvas2D: DrawImage without a size draws the picture at its own size",
                own.GetPixel(3, 3) == (10, 20, 30, 255) && own.GetPixel(4, 4) == (200, 0, 0, 255) && own.GetPixel(5, 5).A == 0);
            report.Check("Canvas2D: an unreadable picture is refused", !own.DrawImage(Path.Combine(dir, "missing.png"), "missing.png", 0, 0, 4, 4, out var missing) && missing is not null);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    public static void Saving(TestReport report)
    {
        report.Check("Canvas2D sprite: sizes clamp to 8..1024; a size without the other is no canvas",
            new PartSprite { CanvasWidth = 3, CanvasHeight = 4000 }.Sanitized() is { CanvasWidth: 8, CanvasHeight: 1024, IsCanvas: true }
            && new PartSprite { CanvasWidth = 64 }.Sanitized() is { CanvasWidth: 0, CanvasHeight: 0, IsCanvas: false });
        var board = new Part("Board", Vector3.Zero, new Vector3(4f, 2f, 0.2f), new Vector3(1f, 1f, 1f), anchored: true)
        {
            Sprite = new PartSprite { CanvasWidth = 256, CanvasHeight = 128, Facing = SpriteFacing.Fixed },
            CanvasImage = new Canvas2D(256, 128)
        };
        var plain = new Part("Plain", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true) { Sprite = new PartSprite() };
        var json = SceneFile.ToJson([board, plain]);
        var dir = Path.Combine(Path.GetTempPath(), "wisko-canvas-save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var workspace = new Workspace();
            workspace.AddPart(board);
            workspace.AddPart(plain);
            var path = Path.Combine(dir, "Scene.json");
            SceneFile.TrySave(workspace, path, out _);
            SceneFile.TryLoad(path, out var parts, out var error);
            var loaded = parts.FirstOrDefault(p => p.Name == "Board");
            report.Check("Canvas2D save: the canvas size survives save and load; the picture is not saved; plain sprites write no canvas keys",
                loaded?.Sprite is { CanvasWidth: 256, CanvasHeight: 128, Facing: SpriteFacing.Fixed } && loaded.CanvasImage is null
                && parts.First(p => p.Name == "Plain").Sprite is { IsCanvas: false }
                && json.Split("CanvasWidth").Length == 2 && !json.Contains("Pixels", StringComparison.Ordinal), error);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private const string Probe = """
        function Start()
          local board = Scene.Find("Board")
          chk("no_canvas", board.Canvas == nil)
          local c = board:AddCanvas(64, 32, { Facing = "Fixed" })
          chk("addcanvas", c ~= nil and c.Width == 64 and c.Height == 32 and board.Sprite ~= nil and board.Sprite.Facing == "Fixed")
          chk("same_proxy", board.Canvas == c)
          c:Clear("#000000")
          chk("clear", c:GetPixel(0, 0) == "#000000FF")
          c:FillRect(10, 10, 4, 4, "#FF0000")
          chk("fillrect", c:GetPixel(11, 11) == "#FF0000FF" and c:GetPixel(15, 11) == "#000000FF")
          c:SetPixel(1, 1, "#00FF0080")
          chk("setpixel", c:GetPixel(1, 1) == "#00FF0080")
          c:FillCircle(40, 16, 6, "#0000FF")
          chk("circle", c:GetPixel(40, 16) == "#0000FFFF")
          c:DrawCircle(40, 16, 10, "#00FFFF", 2)
          c:DrawRect(0, 0, 64, 32, "#FFFFFF", 1)
          c:DrawLine(0, 31.5, 63, 31.5, "#FFFF00")
          c:DrawText("Hi", 2, 2, 12)
          c:DrawImage("Assets/Textures/logo.png", 50, 2, 8, 8)
          chk("image", c:GetPixel(51, 3) == "#112233FF")
          chk("bad_color", not pcall(function() c:FillRect(0, 0, 1, 1, "red") end))
          chk("missing_color", not pcall(function() c:FillRect(0, 0, 1, 1) end))
          chk("bad_number", not pcall(function() c:FillRect(0, 0, 1 / 0, 1, "#FFFFFF") end))
          chk("bad_args", not pcall(function() c:FillRect("a", 0, 1, 1, "#FFFFFF") end))
          chk("bad_size", not pcall(function() board:AddCanvas(4, 4) end))
          chk("too_big", not pcall(function() board:AddCanvas(2048, 64) end))
          chk("bad_image", not pcall(function() c:DrawImage("../outside.png", 0, 0) end))
          chk("missing_image", not pcall(function() c:DrawImage("Assets/Textures/none.png", 0, 0) end))
          chk("not_settable", not pcall(function() c.Width = 3 end))
          chk("bad_member", not pcall(function() return c.Foo end))
          chk("dot_call", not pcall(function() c.Clear() end))
          chk("not_replaceable", not pcall(function() board.Canvas = {} end))
          chk("bad_option", not pcall(function() board:AddCanvas(16, 16, { Texture = "x.png" }) end))
          local plain = Scene.Find("Plain")
          plain:AddSprite()
          chk("sprite_not_canvas", plain.Canvas == nil)
          local saved = Scene.Find("Saved").Canvas
          chk("saved_canvas", saved ~= nil and saved.Width == 16 and saved.Height == 16)
          saved:Clear("#FF00FF")
        end
        """;

    private static readonly string[] ProbeChecks =
    [
        "no_canvas", "addcanvas", "same_proxy", "clear", "fillrect", "setpixel", "circle", "image", "bad_color", "missing_color", "bad_number",
        "bad_args", "bad_size", "too_big", "bad_image", "missing_image", "not_settable", "bad_member", "dot_call", "not_replaceable", "bad_option",
        "sprite_not_canvas", "saved_canvas"
    ];

    public static void Lua(TestReport report, string dir)
    {
        var root = GameplayV5Checks.Project(dir, ("ProbeCanvas", Probe));
        var textures = Path.Combine(root, "Assets", "Textures");
        Directory.CreateDirectory(textures);
        File.WriteAllBytes(Path.Combine(textures, "logo.png"), PngEncoder.EncodeRgba([.. Enumerable.Range(0, 4).SelectMany(_ => new byte[] { 0x11, 0x22, 0x33, 0xFF })], 2, 2));
        var workspace = new Workspace();
        var board = GameplayV5Checks.Add(workspace, "Board", new Vector3(0f, 3f, 0f), new Vector3(4f, 2f, 0.2f), true);
        GameplayV5Checks.Add(workspace, "Plain", new Vector3(5f, 3f, 0f), new Vector3(1f, 1f, 1f), true);
        var saved = GameplayV5Checks.Add(workspace, "Saved", new Vector3(-5f, 3f, 0f), new Vector3(1f, 1f, 1f), true);
        saved.Sprite = new PartSprite { CanvasWidth = 16, CanvasHeight = 16 };
        GameplayV5Checks.AddProbe(workspace, "ProbeCanvas");
        var session = GameplayV5Checks.Begin(root, workspace);
        GameplayV5Checks.Run(session, 2);
        AssertLuaChecks(report, "Canvas2D Lua", session.Log, ProbeChecks);
        AssertNoFaults(report, "Canvas2D Lua", session.Faults);
        var canvas = board.CanvasImage;
        var textPixels = 0;
        if (canvas is not null)
        {
            for (var y = 2; y < 18; y++)
            {
                for (var x = 2; x < 24; x++)
                {
                    var p = canvas.GetPixel(x, y);
                    textPixels += p is { R: > 200, G: > 200, B: > 200 } ? 1 : 0;
                }
            }
        }

        report.Check("Canvas2D Lua: the drawing is on the Part's canvas (text pixels, the yellow bottom line, the frame)",
            canvas is { Width: 64, Height: 32 } && textPixels > 10 && canvas.GetPixel(30, 31) == (255, 255, 0, 255) && canvas.GetPixel(0, 15) == (255, 255, 255, 255),
            $"{textPixels} text pixels; bottom {canvas?.GetPixel(30, 31)}; left {canvas?.GetPixel(0, 15)}");
        report.Check("Canvas2D Lua: a canvas saved in the scene gets its picture when a script draws on it",
            saved.CanvasImage?.GetPixel(8, 8) == (255, 0, 255, 255));
        GameplayV5Checks.End(session, workspace);
        report.Check("Canvas2D Lua: at Stop the pictures go, a canvas made in Play goes, the saved canvas sprite stays",
            board.CanvasImage is null && board.Sprite is null && saved.CanvasImage is null && saved.Sprite is { IsCanvas: true });
    }

    public static void FullscreenPreference(TestReport report)
    {
        var dir = Path.Combine(Path.GetTempPath(), "wisko-fullscreen-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var saveModes = DisplayModes.Available;
        var saveCurrent = DisplayModes.Current;
        try
        {
            report.Check("Fullscreen: Exclusive in the monitor's current mode is the default",
                EditorGraphicsPreferences.Default is { PlayFullscreen: FullscreenKind.Exclusive, ExclusiveWidth: 0, ExclusiveHeight: 0, ExclusiveRefreshRate: 0 });
            var path = Path.Combine(dir, "EditorGraphics.json");
            var chosen = EditorGraphicsPreferences.Default with { PlayFullscreen = FullscreenKind.Borderless, ExclusiveWidth = 1920, ExclusiveHeight = 1080, ExclusiveRefreshRate = 60 };
            report.Check("Fullscreen: the choice and the mode survive saving (per computer)",
                chosen.TrySave(path, out var error) && EditorGraphicsPreferences.Load(path) is { PlayFullscreen: FullscreenKind.Borderless, ExclusiveWidth: 1920, ExclusiveHeight: 1080, ExclusiveRefreshRate: 60 },
                error);
            File.WriteAllText(path, "{ \"FormatVersion\": 1, \"ViewportQuality\": \"Balanced\" }");
            var older = EditorGraphicsPreferences.Load(path);
            File.WriteAllText(path, "{ \"FormatVersion\": 1, \"PlayFullscreen\": \"Sideways\", \"ExclusiveWidth\": -5, \"ExclusiveHeight\": \"tall\", \"ExclusiveRefreshRate\": 9999999 }");
            var odd = EditorGraphicsPreferences.Load(path);
            report.Check("Fullscreen: a file from before the choice, or with odd values, reads as Exclusive in the current mode",
                older is { PlayFullscreen: FullscreenKind.Exclusive, ExclusiveWidth: 0 } && odd is { PlayFullscreen: FullscreenKind.Exclusive, ExclusiveWidth: 0, ExclusiveHeight: 0, ExclusiveRefreshRate: 0 });

            DisplayModes.Set([new(1280, 720, 60), new(1920, 1080, 60), new(1920, 1080, 144), new(1920, 1080, 60), new(0, 0, 60)], new(1920, 1080, 144));
            report.Check("Fullscreen modes: largest first, fastest first, duplicates and empty modes dropped",
                DisplayModes.Available.SequenceEqual([new DisplayMode(1920, 1080, 144), new(1920, 1080, 60), new(1280, 720, 60)]));
            report.Check("Fullscreen modes: a saved mode resolves only when the monitor offers it; 0 is the current mode",
                DisplayModes.Resolve(1280, 720, 60) == new DisplayMode(1280, 720, 60) && DisplayModes.Resolve(800, 600, 60) is null
                && DisplayModes.Resolve(0, 0, 0) == new DisplayMode(1920, 1080, 144));
            var p = EditorGraphicsPreferences.Default;
            var names = RenderingSheet.FullscreenModeNames();
            report.Check("Fullscreen modes: the choice lists Current (…) first, then each mode",
                names.Count == 4 && names[0].StartsWith("Current (1920 × 1080, 144 Hz", StringComparison.Ordinal) && names[3] == "1280 × 720, 60 Hz", string.Join(" | ", names));
            var picked = RenderingSheet.ClickPreference(p, "e.fsmode", SheetHitPart.Option, 3);
            var back = RenderingSheet.ClickPreference(picked, "e.fsmode", SheetHitPart.Option, 0);
            report.Check("Fullscreen modes: picking a mode stores it; Current clears it",
                picked is { ExclusiveWidth: 1280, ExclusiveHeight: 720, ExclusiveRefreshRate: 60 } && RenderingSheet.FullscreenModeIndex(picked) == 3
                && back is { ExclusiveWidth: 0, ExclusiveHeight: 0, ExclusiveRefreshRate: 0 });
            var borderless = RenderingSheet.ClickPreference(p, "e.fullscreen", SheetHitPart.Option, 1);
            report.Check("Fullscreen: the Fullscreen choice switches to Borderless window", borderless.PlayFullscreen == FullscreenKind.Borderless);

            List<string> Keys(EditorGraphicsPreferences preferences, RendererCapabilities capabilities) =>
                [.. EnvironmentSheet.Rows(EnvironmentTab.Rendering, AtmosphereSettings.Default, GraphicsSettings.Default, preferences, capabilities, null, false).Select(r => r.Key)];
            var exclusiveKeys = Keys(p, RendererCapabilities.Full);
            var borderlessKeys = Keys(borderless, RendererCapabilities.Full);
            report.Check("Fullscreen: the Rendering tab shows Fullscreen and (for Exclusive) Screen mode under 3D VIEW (THIS COMPUTER)",
                exclusiveKeys.Contains("e.fullscreen") && exclusiveKeys.Contains("e.fsmode") && borderlessKeys.Contains("e.fullscreen") && !borderlessKeys.Contains("e.fsmode")
                && exclusiveKeys.IndexOf("e.fullscreen") > exclusiveKeys.IndexOf("e.viewport"));
        }
        finally
        {
            DisplayModes.Set(saveModes, saveCurrent);
            Directory.Delete(dir, recursive: true);
        }
    }
}
