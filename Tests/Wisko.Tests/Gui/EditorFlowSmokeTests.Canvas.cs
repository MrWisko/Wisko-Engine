using System.Globalization;
using Wisko.Engine.Core;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering;
using Wisko.Engine.UI;
using Wisko.Engine.World;

namespace Wisko.Tests.Gui;

// Wisko 1.0.0 follow-up: Canvas2D drawn by the Universal renderer in a real editor window (placeholder in Edit Mode, the
// script's picture in Play, a new upload when the script changes it, the picture gone at Stop).
internal static partial class EditorFlowSmokeTests
{
    private static void RunCanvas(Action<string, Action> section, string work, string? screenshotDir, TestReport report)
    {
        section("GUI: Wisko 1.0.0 Canvas2D: a script draws on a canvas sprite in Play (placeholder in Edit Mode, updates, Stop), scripted input", () =>
        {
            var root = Path.Combine(work, "w100-canvas");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            var scripts = Path.Combine(root, "Projects", GraphicsFlow.ProjectName, "Assets", "Scripts");
            Directory.CreateDirectory(scripts);
            File.WriteAllText(Path.Combine(scripts, "CanvasBoard.lua"), CanvasFlow.BoardScript);
            RunSession(report, root, "canvas flow", (app, window) => new CanvasFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
    }

    private sealed class CanvasFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        // Red left half, green right half; after 30 frames, all blue (a second upload).
        public const string BoardScript = """
            local frames = 0
            function Start()
              local c = self.Canvas
              c:Clear("#202020")
              c:FillRect(0, 0, 64, 64, "#FF0000")
              c:FillRect(64, 0, 64, 64, "#00FF00")
            end
            function Update()
              frames = frames + 1
              if frames == 30 then
                self.Canvas:Clear("#0000FF")
              end
            end
            """;

        private Wisko.Engine.Editor.PlayModeController PlayMode => (Wisko.Engine.Editor.PlayModeController)typeof(Renderer).GetField("_playMode", Hidden)!.GetValue(Renderer)!;

        private EditorCamera ViewCamera => (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(Renderer)!;

        // The share of the view's pixels in a strong colour: 'r', 'g' or 'b'.
        private static double Share(byte[] rgba, char channel)
        {
            var count = 0;
            for (var i = 0; i < rgba.Length; i += 4)
            {
                int r = rgba[i], g = rgba[i + 1], b = rgba[i + 2];
                count += channel switch
                {
                    'r' => r > 170 && g < 70 && b < 70 ? 1 : 0,
                    'g' => g > 170 && r < 70 && b < 70 ? 1 : 0,
                    _ => b > 170 && r < 70 && g < 70 ? 1 : 0
                };
            }

            return count / (double)(rgba.Length / 4);
        }

        private static string Shares(byte[] rgba) =>
            string.Create(CultureInfo.InvariantCulture, $"red {Share(rgba, 'r'):P1}, green {Share(rgba, 'g'):P1}, blue {Share(rgba, 'b'):P1}");

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(GraphicsFlow.ProjectName, "open the graphics test"))
            {
                yield return wait;
            }

            yield return 20;
            ViewCamera.Position = new Vector3(0f, 6f, 34f);
            ViewCamera.SetOrientation(-90f, -4f);
            var board = new Part("CanvasBoard", new Vector3(0f, 6f, 18f), new Vector3(10f, 5f, 0.2f), new Vector3(1f, 1f, 1f), anchored: true)
            {
                Sprite = new PartSprite { CanvasWidth = 128, CanvasHeight = 64, Facing = SpriteFacing.Fixed }
            };
            Wisko.Engine.World.ScriptReference.TryCreate("Assets/Scripts/CanvasBoard.lua", out var script);
            board.Scripts.Add(script!);
            Workspace.AddPart(board);
            yield return 20;
            Renderer.TryCaptureViewportThumbnail(320, 180, out var edit);
            Check("Canvas GUI: in Edit Mode a canvas sprite shows its placeholder (one quad, no script colours)",
                Renderer.LastSpriteQuads == 1 && board.CanvasImage is null && Share(edit, 'r') < 0.005 && Share(edit, 'g') < 0.005, Shares(edit));
            foreach (var wait in Shot("w100-canvas-edit"))
            {
                yield return wait;
            }

            Step = "Play: the script draws red and green";
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 12;
            Renderer.TryCaptureViewportThumbnail(320, 180, out var drawn);
            Check("Canvas GUI: in Play the script's picture is drawn in the world (red and green halves)",
                board.CanvasImage is not null && Share(drawn, 'r') > 0.02 && Share(drawn, 'g') > 0.02, Shares(drawn));
            foreach (var wait in Shot("w100-canvas-play"))
            {
                yield return wait;
            }

            yield return 40;
            Renderer.TryCaptureViewportThumbnail(320, 180, out var changed);
            Check("Canvas GUI: when the script changes the picture the new one is shown (all blue, red and green gone)",
                Share(changed, 'b') > 0.04 && Share(changed, 'r') < 0.005 && Share(changed, 'g') < 0.005, Shares(changed));

            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 12;
            Renderer.TryCaptureViewportThumbnail(320, 180, out var stopped);
            Check("Canvas GUI: Stop drops the picture; the placeholder is back (one quad, no blue)",
                !PlayMode.IsPlaying && board.CanvasImage is null && Renderer.LastSpriteQuads == 1 && Share(stopped, 'b') < 0.005, Shares(stopped));
            foreach (var wait in QuitWithoutSaving())
            {
                yield return wait;
            }
        }
    }
}
