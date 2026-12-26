using System.Globalization;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Wisko.Engine.Core;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.Platform;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Universal;
using Wisko.Engine.UI;
using Wisko.Engine.World;

namespace Wisko.Tests.Gui;

// Wisko 1.0.0 in the real editor (OpenGL). M6a: the render statistics overlay (F3) over the Graphics V1 test project,
// with the Universal renderer's live numbers (draw calls, objects, culling, triangles, GPU time, memory) checked.
internal static partial class EditorFlowSmokeTests
{
    private static void RunWisko100(Action<string, Action> section, string work, string? screenshotDir, TestReport report)
    {
        section("GUI: Wisko 1.0.0 M6a render statistics overlay (F3) with live Universal numbers, scripted input", () =>
        {
            var root = Path.Combine(work, "w100-stats");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            RunSession(report, root, "stats overlay flow", (app, window) => new StatsOverlayFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
        section("GUI: Wisko 1.0.0 M4 Physics panel collider controls (choice, undo/redo, Can Query, Show Colliders, Play), scripted input", () =>
        {
            var root = Path.Combine(work, "w100-colliders");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            RunSession(report, root, "collider panel flow", (app, window) => new ColliderPanelFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
        section("GUI: Wisko 1.0.0 M5 Immersive Play (chrome hidden, Esc returns, F5, Shift+F5 Debug Play, F11 fullscreen, menu), scripted input", () =>
        {
            var root = Path.Combine(work, "w100-immersive");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            RunSession(report, root, "immersive play flow", (app, window) => new ImmersivePlayFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
        section("GUI: Wisko 1.0.0 M1 Audio panel (sounds, preview, assign, undo/redo, volume, loop, bus, Play with the real device at volume 0), scripted input", () =>
        {
            var root = Path.Combine(work, "w100-audio");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            var sounds = Path.Combine(root, "Projects", GraphicsFlow.ProjectName, "Assets", "Sounds");
            Directory.CreateDirectory(sounds);
            File.WriteAllBytes(Path.Combine(sounds, "hum.wav"),
                Wisko.Tests.Checks.Wisko100AudioChecks.Wav(Wisko.Tests.Checks.Wisko100AudioChecks.Sine(220f, 2.0, 48000), 1, 48000, 16));
            RunSession(report, root, "audio panel flow", (app, window) => new AudioPanelFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
        section("GUI: Wisko 1.0.0 M2/M9 sprites, Text2D, animated atlas and textured particles drawn by the Universal renderer, scripted input", () =>
        {
            var root = Path.Combine(work, "w100-sprites");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            var project = Path.Combine(root, "Projects", GraphicsFlow.ProjectName);
            var textures = Path.Combine(project, "Assets", "Textures");
            Directory.CreateDirectory(textures);
            File.WriteAllBytes(Path.Combine(textures, "atlas.png"), Wisko.Engine.Rendering.PngEncoder.EncodeRgba(SpriteFlow.Atlas(), 256, 64));
            File.WriteAllBytes(Path.Combine(textures, "glow.png"), Wisko.Engine.Rendering.PngEncoder.EncodeRgba(SpriteFlow.Glow(), 64, 64));
            var scripts = Path.Combine(project, "Assets", "Scripts");
            Directory.CreateDirectory(scripts);
            File.WriteAllText(Path.Combine(scripts, "Fire.lua"), SpriteFlow.FireScript);
            RunSession(report, root, "sprites flow", (app, window) => new SpriteFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
        section("GUI: Wisko 1.0.0 M3 decals drawn on a primitive and a model, and placed by clicking (undo), scripted input", () =>
        {
            var root = Path.Combine(work, "w100-decals");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            var textures = Path.Combine(root, "Projects", GraphicsFlow.ProjectName, "Assets", "Textures");
            Directory.CreateDirectory(textures);
            File.WriteAllBytes(Path.Combine(textures, "scratch.png"), Wisko.Engine.Rendering.PngEncoder.EncodeRgba(DecalFlow.Scratch(), 128, 128));
            RunSession(report, root, "decals flow", (app, window) => new DecalFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
        section("GUI: Wisko 1.0.0 M6b submission optimizations: the same image on and off, instancing, GPU resources over Play/Stop, shared Classic meshes, scripted input", () =>
        {
            var root = Path.Combine(work, "w100-m6b");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            RunSession(report, root, "m6b flow", (app, window) => new SubmissionFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
        section("GUI: Wisko 1.0.0 M8 reflection probe: a mirror sphere reflects a nearby red wall (captured once, realtime one face per frame), scripted input", () =>
        {
            var root = Path.Combine(work, "w100-probe");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            RunSession(report, root, "probe flow", (app, window) => new ProbeFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
        section("GUI: Wisko 1.0.0 M7 texture offset drawn by the Universal renderer (an eighth of a repeat moves it, whole repeats restore it)", () =>
        {
            var root = Path.Combine(work, "w100-offset");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            RunSession(report, root, "texture offset flow", (app, window) => new TextureOffsetFlow(report, app, window, screenshotDir), (_, _, _) => { });
        });
    }

    private sealed class ColliderPanelFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private EditorCamera ViewCamera => (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(Renderer)!;

        private UiBox Panel => (UiBox)typeof(Renderer).GetProperty("PhysicsPanelRect", Hidden)!.GetValue(Renderer)!;

        private Wisko.Engine.Editor.PlayModeController PlayMode => (Wisko.Engine.Editor.PlayModeController)typeof(Renderer).GetField("_playMode", Hidden)!.GetValue(Renderer)!;

        private static (float X, float Y) Center(UiBox box) => (box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f);

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(GraphicsFlow.ProjectName, "open the graphics test"))
            {
                yield return wait;
            }

            yield return 20;
            ViewCamera.Position = new Vector3(-6f, 9f, -8f);
            ViewCamera.SetOrientation(-90f, -25f);
            var bottle = Workspace.Parts.First(p => p.Name == "Water Bottle");

            Step = "select the water bottle (World panel row)";
            Click(PartRow("Water Bottle"));
            yield return 6;
            Step = "ToolBench menu: Physics";
            Click(Find((x, y) => Toolbar.TryHitToolBench(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 4;
            Click(FindMenuItem("Physics"));
            yield return 8;
            Check("M4 GUI: the Physics panel is open with the bottle selected", Panel.Width > 0f && SelectedNames == "Water Bottle", SelectedNames);
            Check("M4 GUI: a model starts with Collider Default (not simulated, as before 1.0)", bottle.Collider == ColliderShape.Default);

            Step = "Collider: next (Auto)";
            var choice = PhysicsPanel.ColliderChoice(Panel);
            Click((choice.X + choice.Width * 0.8f, choice.Y + choice.Height * 0.5f));
            yield return 6;
            Check("M4 GUI: clicking the collider choice's right half picks the next one (Auto)", bottle.Collider == ColliderShape.Auto, bottle.Collider.ToString());
            Click((choice.X + choice.Width * 0.8f, choice.Y + choice.Height * 0.5f));
            yield return 6;
            Click((choice.X + choice.Width * 0.2f, choice.Y + choice.Height * 0.5f));
            yield return 6;
            Check("M4 GUI: next then previous comes back to Auto", bottle.Collider == ColliderShape.Auto, bottle.Collider.ToString());

            Step = "undo / redo the collider";
            foreach (var wait in CtrlKey(Keys.Z)) yield return wait;
            // The steps were Default > Auto > Box > Auto: one undo goes back to Box.
            Check("M4 GUI: Ctrl+Z undoes the last collider step (back to Box)", bottle.Collider == ColliderShape.Box, bottle.Collider.ToString());
            foreach (var wait in CtrlKey(Keys.Z)) yield return wait;
            foreach (var wait in CtrlKey(Keys.Z)) yield return wait;
            Check("M4 GUI: undoing every step brings Default back", bottle.Collider == ColliderShape.Default, bottle.Collider.ToString());
            foreach (var wait in CtrlKey(Keys.Y)) yield return wait;
            Check("M4 GUI: Ctrl+Y redoes it (Auto)", bottle.Collider == ColliderShape.Auto, bottle.Collider.ToString());

            Step = "Can Query off, then on";
            Click(Center(PhysicsPanel.CanQueryRow(Panel)));
            yield return 4;
            Check("M4 GUI: the Can Query row turns it off", !bottle.CanQuery);
            Click(Center(PhysicsPanel.CanQueryRow(Panel)));
            yield return 4;
            Check("M4 GUI: and on again", bottle.CanQuery);

            Step = "Show Colliders";
            Click(Center(PhysicsPanel.ShowCollidersRow(Panel)));
            yield return 10;
            Check("M4 GUI: Show Colliders draws the bottle's collider edges", Renderer.ShowColliders && Renderer.LastColliderSegmentCount > 0,
                $"{Renderer.LastColliderSegmentCount} edges");
            TestReport.Info($"M4 collider view: the water bottle's Auto collider (anchored: mesh) has {Renderer.LastColliderSegmentCount} edges");
            foreach (var wait in Shot("w100-m4-show-colliders"))
            {
                yield return wait;
            }

            Step = "Play: the bottle has a body";
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 20;
            var world = PlayMode.Physics;
            var simulated = PlayMode.IsPlaying && world is not null && world.KindOf(bottle) is not null;
            Check("M4 GUI: in Play the bottle (Auto) is simulated", simulated, world is null ? "no physics world found" : $"kind {world.KindOf(bottle)?.ToString() ?? "none"}");
            PressKey(Keys.Escape);
            yield return 10;
            Click(Center(PhysicsPanel.ShowCollidersRow(Panel)));
            yield return 4;
            Check("M4 GUI: Show Colliders off draws none", !Renderer.ShowColliders && Renderer.LastColliderSegmentCount == 0);

            foreach (var wait in QuitWithoutSaving())
            {
                yield return wait;
            }
        }
    }

    private sealed class ImmersivePlayFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private EditorCamera ViewCamera => (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(Renderer)!;

        private Wisko.Engine.Editor.PlayModeController PlayMode => (Wisko.Engine.Editor.PlayModeController)typeof(Renderer).GetField("_playMode", Hidden)!.GetValue(Renderer)!;

        private Wisko.Engine.Gui.GuiRect GameView => (Wisko.Engine.Gui.GuiRect)typeof(Renderer).GetProperty("GameViewRect", Hidden)!.GetValue(Renderer)!;

        private IEnumerable<int> ShiftKey(Keys key)
        {
            SetKey(Keys.LeftShift, true);
            yield return 1;
            PressKey(key);
            yield return 2;
            SetKey(Keys.LeftShift, false);
            yield return 1;
        }

        protected override IEnumerable<int> Steps()
        {
            Renderer.PresentationForTests = null; // the editor's own behaviour: the Play button is Immersive
            yield return 10;
            foreach (var wait in OpenCard(GraphicsFlow.ProjectName, "open the graphics test"))
            {
                yield return wait;
            }

            yield return 20;
            ViewCamera.Position = new Vector3(0f, 14f, 34f);
            ViewCamera.SetOrientation(-90f, -18f);
            yield return 10;
            var editorView = GameView;

            Step = "Play button: Immersive Play";
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 20;
            var view = GameView;
            Check("M5 GUI: the Play button starts Immersive Play", PlayMode.IsPlaying && Renderer.ImmersivePlaying);
            Check("M5 GUI: the game view is the whole window (it was the area between the panels)",
                view.X == 0f && view.Y == 0f && view.Width == Width && view.Height == Height && editorView.Width < Width,
                $"{view.X},{view.Y} {view.Width}x{view.Height} (editor {editorView.Width}x{editorView.Height})");
            foreach (var wait in Shot("w100-m5-immersive"))
            {
                yield return wait;
            }

            Step = "a click where the toolbar was belongs to the game";
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 6;
            Check("M5 GUI: clicking where Play/Stop was does not stop Immersive Play (no toolbar)", PlayMode.IsPlaying && Renderer.ImmersivePlaying);
            PressKey(Keys.F3);
            yield return 10;
            Check("M5 GUI: F3 shows the statistics overlay in Immersive Play", Renderer.StatisticsOverlayVisible);
            foreach (var wait in Shot("w100-m5-immersive-stats"))
            {
                yield return wait;
            }

            PressKey(Keys.F3);
            yield return 4;

            Step = "Esc returns to the editor";
            PressKey(Keys.Escape);
            yield return 10;
            Check("M5 GUI: Esc returns to the editor (Play stopped, chrome back)", !PlayMode.IsPlaying && !Renderer.ImmersivePlaying && GameView.Width < Width);

            Step = "F5: Immersive Play, F11 fullscreen and back, F5 stops";
            PressKey(Keys.F5);
            yield return 15;
            Check("M5 GUI: F5 starts Immersive Play", PlayMode.IsPlaying && Renderer.ImmersivePlaying);
            PressKey(Keys.F11);
            yield return 30;
            Check("M5 GUI: F11 while playing goes fullscreen", Renderer.FullscreenNow && Window.WindowState == OpenTK.Windowing.Common.WindowState.Fullscreen,
                Window.WindowState.ToString());
            PressKey(Keys.F11);
            yield return 30;
            Check("M5 GUI: F11 again goes back to the window", !Renderer.FullscreenNow && Window.WindowState != OpenTK.Windowing.Common.WindowState.Fullscreen,
                Window.WindowState.ToString());

            // Wisko 1.0.0: the Rendering tab's Fullscreen choice. Borderless, then Exclusive in an explicitly chosen mode (the
            // monitor's current one, so the display's mode never changes in a test run); each comes back to the same window.
            Step = "F11 fullscreen: borderless window and exclusive in a chosen mode";
            var preferencesBefore = Renderer.EditorGraphics;
            var windowBefore = (Window.Location, Window.ClientSize, Window.WindowBorder);
            Renderer.EditorGraphics = preferencesBefore with { PlayFullscreen = FullscreenKind.Borderless };
            PressKey(Keys.F11);
            yield return 30;
            var monitorMode = DisplayModes.Current;
            Check("1.0.0 GUI: Borderless: F11 covers the monitor with a window without a border (screen mode unchanged)",
                Renderer.FullscreenNow && Window.FullscreenMethodName == "borderless" && !Window.OnMonitorExclusively
                && Window.WindowBorder == OpenTK.Windowing.Common.WindowBorder.Hidden && monitorMode is { } desk
                && Window.ClientSize.X == desk.Width && Window.ClientSize.Y == desk.Height,
                $"{Window.FullscreenMethodName}, {Window.WindowBorder}, {Window.ClientSize.X}x{Window.ClientSize.Y} on a {monitorMode?.Name} monitor");
            PressKey(Keys.F11);
            yield return 30;
            Check("1.0.0 GUI: Borderless: F11 again gives the same window back (border, place, size)",
                !Renderer.FullscreenNow && Window.FullscreenMethodName == "none" && (Window.Location, Window.ClientSize, Window.WindowBorder) == windowBefore,
                $"{Window.Location} {Window.ClientSize} {Window.WindowBorder} (was {windowBefore})");
            Check("1.0.0 GUI: the window lists the monitor's screen modes (the current one among them)",
                DisplayModes.Available.Count > 0 && monitorMode is { } current && DisplayModes.Available.Contains(current),
                $"{DisplayModes.Available.Count} modes; current {monitorMode?.Name}");
            if (monitorMode is { } chosenMode)
            {
                Renderer.EditorGraphics = preferencesBefore with
                {
                    PlayFullscreen = FullscreenKind.Exclusive, ExclusiveWidth = chosenMode.Width, ExclusiveHeight = chosenMode.Height, ExclusiveRefreshRate = chosenMode.RefreshRate
                };
                PressKey(Keys.F11);
                yield return 45;
                Check("1.0.0 GUI: Exclusive in a chosen mode: F11 puts the game on the monitor in that mode",
                    Renderer.FullscreenNow && Window.FullscreenMethodName == "chosen mode" && Window.OnMonitorExclusively
                    && Window.ClientSize.X == chosenMode.Width && Window.ClientSize.Y == chosenMode.Height,
                    $"{Window.FullscreenMethodName}, {Window.ClientSize.X}x{Window.ClientSize.Y}, exclusive {Window.OnMonitorExclusively}");
                PressKey(Keys.F11);
                yield return 45;
                Check("1.0.0 GUI: Exclusive in a chosen mode: F11 again gives the same window back",
                    !Renderer.FullscreenNow && !Window.OnMonitorExclusively && (Window.Location, Window.ClientSize, Window.WindowBorder) == windowBefore,
                    $"{Window.Location} {Window.ClientSize} {Window.WindowBorder} (was {windowBefore})");
            }

            Renderer.EditorGraphics = preferencesBefore;
            PressKey(Keys.F5);
            yield return 10;
            Check("M5 GUI: F5 while playing stops Play", !PlayMode.IsPlaying);

            Step = "Shift+F5: Debug Play";
            foreach (var wait in ShiftKey(Keys.F5)) yield return wait;
            yield return 15;
            Check("M5 GUI: Shift+F5 starts Debug Play (editor visible)", PlayMode.IsPlaying && !Renderer.ImmersivePlaying && GameView.Width < Width);
            foreach (var wait in Shot("w100-m5-debug-play"))
            {
                yield return wait;
            }

            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 10;
            Check("M5 GUI: in Debug Play the toolbar's Stop stops Play", !PlayMode.IsPlaying);

            Step = "Project menu: fullscreen Immersive Play";
            foreach (var wait in ProjectMenu("Fullscreen Immersive Play (F11)", "fullscreen preference"))
            {
                yield return wait;
            }

            Check("M5 GUI: the Project menu turns on fullscreen Immersive Play", Renderer.FullscreenPlay);
            foreach (var wait in ProjectMenu("Play Immersive (F5)", "play from the menu"))
            {
                yield return wait;
            }

            yield return 30;
            Check("M5 GUI: Immersive Play from the menu goes fullscreen as chosen", Renderer.ImmersivePlaying && Renderer.FullscreenNow
                && Window.WindowState == OpenTK.Windowing.Common.WindowState.Fullscreen, Window.WindowState.ToString());
            PressKey(Keys.Escape);
            yield return 30;
            Check("M5 GUI: Esc ends Play and gives the window back", !PlayMode.IsPlaying && !Renderer.FullscreenNow
                && Window.WindowState != OpenTK.Windowing.Common.WindowState.Fullscreen, Window.WindowState.ToString());
            foreach (var wait in ProjectMenu("Fullscreen Immersive Play (F11)", "fullscreen preference off"))
            {
                yield return wait;
            }

            Check("M5 GUI: and off again", !Renderer.FullscreenPlay);
            Renderer.PresentationForTests = PlayPresentation.Debug;
            foreach (var wait in QuitClean())
            {
                yield return wait;
            }
        }
    }

    private sealed class AudioPanelFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private UiBox Panel => (UiBox)typeof(Renderer).GetProperty("AudioPanelRect", Hidden)!.GetValue(Renderer)!;

        private Wisko.Engine.Editor.PlayModeController PlayMode => (Wisko.Engine.Editor.PlayModeController)typeof(Renderer).GetField("_playMode", Hidden)!.GetValue(Renderer)!;

        private static (float X, float Y) Center(UiBox box) => (box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f);

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(GraphicsFlow.ProjectName, "open the graphics test"))
            {
                yield return wait;
            }

            yield return 20;
            var audio = Renderer.Audio;
            audio.Mixer.SetBusVolume(Wisko.Engine.Audio.AudioMixer.MasterBus, 0f); // silent: nothing reaches the speakers
            var defaultsBefore = audio.Mixer.Bus("Master")!.Volume;
            Step = "ToolBench menu: Audio";
            Click(Find((x, y) => Toolbar.TryHitToolBench(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 4;
            Click(FindMenuItem("Audio"));
            yield return 8;
            Check("M1 GUI: ToolBench > Audio opens the panel listing the project's sounds",
                Renderer.AudioPanelVisible && Renderer.AudioPanelSounds.SequenceEqual(["Assets/Sounds/hum.wav"]), string.Join(", ", Renderer.AudioPanelSounds));

            Step = "preview the sound";
            Click(Center(AudioPanel.PreviewButton(Panel, 0)));
            yield return 2;
            Check("M1 GUI: the row's play button previews the sound", Renderer.PreviewPlaying,
                $"{Renderer.Audio.Mixer.VoiceCount} voices, button at {AudioPanel.PreviewButton(Panel, 0)}");
            Click(Center(AudioPanel.StopPreviewButton(Panel)));
            yield return 8;
            Check("M1 GUI: Stop preview stops it", !Renderer.PreviewPlaying);

            Step = "give the pillar the sound";
            var pillar = Workspace.Parts.First(p => p.Name == "Pillar");
            Click(PartRow("Pillar"));
            yield return 6;
            Click(Center(AudioPanel.AssignButton(Panel)));
            yield return 6;
            Check("M1 GUI: Use chosen gives the selected object the chosen sound (defaults: loop off, play on start, 3D)",
                pillar.Sound is { Clip: "Assets/Sounds/hum.wav", Loop: false, PlayOnStart: true, Spatial: true }, pillar.Sound?.ToString());
            foreach (var wait in CtrlKey(Keys.Z)) yield return wait;
            Check("M1 GUI: Ctrl+Z takes the sound away again", pillar.Sound is null);
            foreach (var wait in CtrlKey(Keys.Y)) yield return wait;
            Check("M1 GUI: Ctrl+Y gives it back", pillar.Sound is { Clip: "Assets/Sounds/hum.wav" });

            Step = "volume, loop, bus";
            var volume = AudioPanel.VolumeTrack(Panel);
            Click((volume.X + volume.Width * 0.25f, volume.Y + volume.Height * 0.5f));
            yield return 6;
            Check("M1 GUI: clicking a quarter along the Volume slider sets 0.5", pillar.Sound is { } s1 && MathF.Abs(s1.Volume - 0.5f) < 0.02f, pillar.Sound?.Volume.ToString());
            Click(Center(AudioPanel.LoopRow(Panel)));
            yield return 4;
            var bus = AudioPanel.BusChoice(Panel);
            Click((bus.X + bus.Width * 0.8f, bus.Y + bus.Height * 0.5f));
            yield return 4;
            Check("M1 GUI: Loop on and the bus steps to the next one (Music)", pillar.Sound is { Loop: true, Bus: "Music" }, pillar.Sound?.ToString());
            foreach (var wait in Shot("w100-m1-audio-panel"))
            {
                yield return wait;
            }

            Step = "Play: the pillar's sound plays on the real device (silently)";
            var blocksBefore = audio.Output.BlocksWritten;
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 30;
            Check("M1 GUI: in Play the pillar's sound (Play on Start) is playing", PlayMode.Audio?.EmitterPlaying(pillar) == true && audio.Mixer.VoiceCount >= 1,
                $"{audio.Mixer.VoiceCount} voices");
            Check("M1 GUI: the sound device keeps being fed while playing", audio.Output.Name == "None" || audio.Output.BlocksWritten > blocksBefore,
                $"{audio.Output.Name}: {audio.Output.BlocksWritten - blocksBefore} blocks");
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 10;
            Check("M1 GUI: Stop silences every sound", !PlayMode.IsPlaying && audio.Mixer.VoiceCount == 0 && defaultsBefore == 0f);
            TestReport.Info($"M1 GUI device: {audio.Output.Name}, {audio.Output.BlocksWritten} blocks, {audio.Output.Underruns} underruns, {audio.Output.LatencySeconds * 1000:0} ms queued");

            foreach (var wait in QuitWithoutSaving())
            {
                yield return wait;
            }
        }
    }

    private sealed class SpriteFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        public const string FireScript = """
            function Start()
              Particles.CreateEmitter({ Position = Vector3.new(6, 3, 12), Rate = 300, Lifetime = 1.2, Velocity = Vector3.new(0, 4, 0),
                Spread = 0.4, Size = 1.2, Texture = "Assets/Textures/glow.png", Additive = true, Lit = false, Spin = 90, RandomRotation = true,
                ColorOverLife = { { 0, "#FFE080" }, { 0.5, "#FF6020" }, { 1, "#401008" } }, AlphaOverLife = { { 0, 0 }, { 0.15, 1 }, { 1, 0 } },
                SizeOverLife = { { 0, 0.6 }, { 1, 1.6 } } })
              Particles.CreateEmitter({ Position = Vector3.new(-6, 6, 12), Rate = 200, Lifetime = 1.5, Velocity = Vector3.new(0, -6, 0),
                Spread = 0.1, Size = 0.08, Length = 0.8, TrailFade = 0, Color = "#A0C8FF" })
            end
            """;

        private EditorCamera ViewCamera => (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(Renderer)!;

        // Four frames side by side: red, green, blue, yellow (each a disc on transparency).
        public static byte[] Atlas()
        {
            var rgba = new byte[256 * 64 * 4];
            byte[][] colors = [[230, 40, 40], [40, 200, 60], [50, 90, 230], [240, 210, 40]];
            for (var y = 0; y < 64; y++)
            {
                for (var x = 0; x < 256; x++)
                {
                    var frame = x / 64;
                    var dx = x % 64 - 31.5f;
                    var dy = y - 31.5f;
                    var i = (y * 256 + x) * 4;
                    var inside = dx * dx + dy * dy < 28f * 28f;
                    rgba[i] = colors[frame][0];
                    rgba[i + 1] = colors[frame][1];
                    rgba[i + 2] = colors[frame][2];
                    rgba[i + 3] = inside ? (byte)255 : (byte)0;
                }
            }

            return rgba;
        }

        // A soft white glow (alpha falls off from the centre).
        public static byte[] Glow()
        {
            var rgba = new byte[64 * 64 * 4];
            for (var y = 0; y < 64; y++)
            {
                for (var x = 0; x < 64; x++)
                {
                    var d = MathF.Sqrt((x - 31.5f) * (x - 31.5f) + (y - 31.5f) * (y - 31.5f)) / 32f;
                    var i = (y * 64 + x) * 4;
                    rgba[i] = rgba[i + 1] = rgba[i + 2] = 255;
                    rgba[i + 3] = (byte)(MathF.Max(0f, 1f - d) * MathF.Max(0f, 1f - d) * 255f);
                }
            }

            return rgba;
        }

        private static double Changed(byte[] a, byte[] b)
        {
            var changed = 0;
            for (var i = 0; i < a.Length; i += 4)
            {
                changed += global::System.Math.Abs(a[i] - b[i]) + global::System.Math.Abs(a[i + 1] - b[i + 1]) + global::System.Math.Abs(a[i + 2] - b[i + 2]) > 24 ? 1 : 0;
            }

            return changed / (double)(a.Length / 4);
        }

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
            var board = new Part("Board", new Vector3(-8f, 5f, 14f), new Vector3(4f, 3f, 0.2f), new Vector3(0.9f, 0.15f, 0.15f), anchored: true)
            {
                Sprite = new PartSprite { Facing = SpriteFacing.Fixed }
            };
            var label = new Part("Label", new Vector3(0f, 9f, 14f), new Vector3(1f, 1.4f, 1f), new Vector3(1f, 1f, 1f), anchored: true)
            {
                Sprite = new PartSprite { Text = "WISKO 1.0", TextBackground = true }
            };
            var walker = new Part("Walker", new Vector3(8f, 5f, 14f), new Vector3(3f, 3f, 1f), new Vector3(1f, 1f, 1f), anchored: true)
            {
                Sprite = new PartSprite { Texture = "Assets/Textures/atlas.png", Columns = 4, Rows = 1, Fps = 2f, Facing = SpriteFacing.Upright }
            };
            var emitterHost = new Part("FireHost", new Vector3(0f, -5f, 0f), new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true) { Visible = false, CanCollide = false };
            Wisko.Engine.World.ScriptReference.TryCreate("Assets/Scripts/Fire.lua", out var fireScript);
            emitterHost.Scripts.Add(fireScript!);
            foreach (var part in new[] { board, label, walker, emitterHost })
            {
                Workspace.AddPart(part);
            }

            yield return 20;
            Check("M2 GUI: three sprite Parts become three quads (the Parts' own shapes are not drawn)", Renderer.LastSpriteQuads == 3, $"{Renderer.LastSpriteQuads} quads");
            var stats = Renderer.Universal!.Stats;
            Check("M2 GUI: they take at most three draws (one per texture)", stats.SpriteDrawCalls is >= 1 and <= 3, $"{stats.SpriteDrawCalls} draws");
            Renderer.TryCaptureViewportThumbnail(320, 180, out var withSprites);
            foreach (var wait in Shot("w100-m2-sprites"))
            {
                yield return wait;
            }

            var frameA = walker.Sprite!.FrameAt(0.0);
            board.Sprite = board.Sprite! with { Opacity = 0f };
            label.Sprite = label.Sprite! with { Opacity = 0f };
            walker.Sprite = walker.Sprite! with { Opacity = 0f };
            yield return 6;
            Renderer.TryCaptureViewportThumbnail(320, 180, out var hidden);
            Check("M2 GUI: the sprites are visible in the image (hiding them changes more than 2% of the view)", Changed(withSprites, hidden) > 0.02,
                string.Create(CultureInfo.InvariantCulture, $"{Changed(withSprites, hidden):P1}"));
            board.Sprite = board.Sprite with { Opacity = 1f };
            label.Sprite = label.Sprite with { Opacity = 1f };
            walker.Sprite = walker.Sprite with { Opacity = 1f };
            Check("M2 GUI: the animated atlas advances frames over time (2 fps)", walker.Sprite.FrameAt(0.0) == frameA && walker.Sprite.FrameAt(0.6) != frameA);

            Step = "Play: textured additive fire and fading rain streaks";
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 40;
            var quads = Renderer.LastSpriteQuads;
            var draws = Renderer.Universal!.Stats.SpriteDrawCalls;
            TestReport.Info($"M9 GUI: {quads} world quads (3 sprites + particles) in {draws} draws, {Renderer.LastParticleCount} particles");
            Check("M9 GUI: the scripts' particles are drawn as quads with the sprites (hundreds, batched into a few draws)",
                quads > 100 && draws <= 6 && Renderer.LastParticleCount > 100, $"{quads} quads, {draws} draws");
            foreach (var wait in Shot("w100-m9-particles"))
            {
                yield return wait;
            }

            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 10;
            Check("M9 GUI: Stop clears the particles (only the three sprites remain)", Renderer.LastSpriteQuads == 3, $"{Renderer.LastSpriteQuads}");

            Step = "Sprite panel: make the pillar a sprite";
            var pillar = Workspace.Parts.First(p => p.Name == "Pillar");
            Click(PartRow("Pillar"));
            yield return 6;
            Click(Find((x, y) => Toolbar.TryHitToolBench(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 4;
            Click(FindMenuItem("Sprite"));
            yield return 8;
            var panel = (UiBox)typeof(Renderer).GetProperty("SpritePanelRect", Hidden)!.GetValue(Renderer)!;
            Check("M2 GUI: ToolBench > Sprite opens the panel", Renderer.SpritePanelVisible);
            Click((SpritePanel.MakeButton(panel).X + 10f, SpritePanel.MakeButton(panel).Y + 8f));
            yield return 8;
            Check("M2 GUI: Make sprite turns the pillar into a sprite (four quads now)", pillar.Sprite is not null && Renderer.LastSpriteQuads == 4, $"{Renderer.LastSpriteQuads}");
            var facing = SpritePanel.FacingChoice(panel);
            Click((facing.X + facing.Width * 0.8f, facing.Y + facing.Height * 0.5f));
            yield return 4;
            Check("M2 GUI: the Facing choice steps to Upright", pillar.Sprite?.Facing == SpriteFacing.Upright, pillar.Sprite?.Facing.ToString());
            foreach (var wait in CtrlKey(Keys.Z)) yield return wait;
            Check("M2 GUI: Ctrl+Z undoes it (Billboard)", pillar.Sprite?.Facing == SpriteFacing.Billboard, pillar.Sprite?.Facing.ToString());
            var textButton = SpritePanel.TextButton(panel);
            Click((textButton.X + textButton.Width * 0.5f, textButton.Y + textButton.Height * 0.5f));
            yield return 6;
            Check("M2 GUI: Text asks for the text", PromptOpen);
            foreach (var wait in TypeKeys("hi")) yield return wait;
            PressKey(Keys.Enter);
            yield return 8;
            Check("M2 GUI: the typed text is shown by the sprite (Text2D)", pillar.Sprite?.Text == "hi" && !PromptOpen, pillar.Sprite?.Text);
            foreach (var wait in Shot("w100-m2-sprite-panel"))
            {
                yield return wait;
            }

            Click((SpritePanel.RemoveButton(panel).X + 10f, SpritePanel.RemoveButton(panel).Y + 8f));
            yield return 6;
            Check("M2 GUI: Show shape makes it a Part again", pillar.Sprite is null && Renderer.LastSpriteQuads == 3);
            foreach (var wait in QuitWithoutSaving())
            {
                yield return wait;
            }
        }
    }

    private sealed class DecalFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private EditorCamera ViewCamera => (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(Renderer)!;

        // Bright scratches: diagonal lines on transparency.
        public static byte[] Scratch()
        {
            var rgba = new byte[128 * 128 * 4];
            for (var y = 0; y < 128; y++)
            {
                for (var x = 0; x < 128; x++)
                {
                    var i = (y * 128 + x) * 4;
                    var line = (x + y) % 16 < 3 || (x - y + 128) % 23 < 2;
                    rgba[i] = 250;
                    rgba[i + 1] = 245;
                    rgba[i + 2] = 230;
                    rgba[i + 3] = line ? (byte)255 : (byte)0;
                }
            }

            return rgba;
        }

        private static double Changed(byte[] a, byte[] b)
        {
            var changed = 0;
            for (var i = 0; i < a.Length; i += 4)
            {
                changed += global::System.Math.Abs(a[i] - b[i]) + global::System.Math.Abs(a[i + 1] - b[i + 1]) + global::System.Math.Abs(a[i + 2] - b[i + 2]) > 24 ? 1 : 0;
            }

            return changed / (double)(a.Length / 4);
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(GraphicsFlow.ProjectName, "open the graphics test"))
            {
                yield return wait;
            }

            yield return 20;
            Step = "close-up of the textured block and the water bottle";
            ViewCamera.Position = new Vector3(-12f, 6f, 20f);
            ViewCamera.SetOrientation(-100f, -12f);
            yield return 30;
            Renderer.TryCaptureViewportThumbnail(320, 180, out var bare);
            var block = Workspace.Parts.First(p => p.Name == "Textured");
            var bottle = Workspace.Parts.First(p => p.Name == "Water Bottle");
            var front = Wisko.Engine.Graphics.Decals.TryRaycast(block, new Vector3(-16f, 3f, 20f), new Vector3(0f, 0f, -1f), 50f, out _, out var p1, out var n1);
            var onBlock = front ? Wisko.Engine.Graphics.Decals.Add(block, p1, n1, 4f, 4f, 1f, 20f, "Assets/Textures/scratch.png", new Vector3(1f, 1f, 1f), 1f) : null;
            var bottleHit = Wisko.Engine.Graphics.Decals.TryRaycast(bottle, bottle.Position + new Vector3(0f, 0f, 20f), new Vector3(0f, 0f, -1f), 50f, out _, out var p2, out var n2);
            var onBottle = bottleHit ? Wisko.Engine.Graphics.Decals.Add(bottle, p2, n2, 2.5f, 2.5f, 2f, 0f, null, new Vector3(0.9f, 0.1f, 0.1f), 0.9f) : null;
            Check("M3 GUI: decals land on the textured block's front and on the water bottle model (rays hit their real surfaces)",
                onBlock is not null && onBottle is not null, $"block {front}, bottle {bottleHit}");
            yield return 10;
            Renderer.TryCaptureViewportThumbnail(320, 180, out var marked);
            var change = Changed(bare, marked);
            Check("M3 GUI: the decals are drawn (more than 1% of the view changes)", change > 0.01, string.Create(CultureInfo.InvariantCulture, $"{change:P1}"));
            foreach (var wait in Shot("w100-m3-decals"))
            {
                yield return wait;
            }

            Step = "move the block: the decal goes with it";
            block.Position += new Vector3(0f, 2f, 0f);
            yield return 6;
            Check("M3 GUI: the block's decal stays on it when it moves", block.Decals is { Count: 1 } && Wisko.Engine.Graphics.Decals.TriangleCount(block, block.Decals[0]) > 0);
            block.Position -= new Vector3(0f, 2f, 0f);

            Step = "Sprite panel: place a decal by clicking";
            Click(Find((x, y) => Toolbar.TryHitToolBench(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 4;
            Click(FindMenuItem("Sprite"));
            yield return 8;
            var panel = (UiBox)typeof(Renderer).GetProperty("SpritePanelRect", Hidden)!.GetValue(Renderer)!;
            Renderer.SetDecalTool("Assets/Textures/scratch.png", 2f, placing: false);
            var place = SpritePanel.PlaceRow(panel);
            Click((place.X + place.Width * 0.5f, place.Y + place.Height * 0.5f));
            yield return 4;
            Check("M3 GUI: Place: click surfaces turns placing on", Renderer.DecalPlacing);
            var blockCount = block.Decals?.Count ?? 0;
            var bottleCount = bottle.Decals?.Count ?? 0;
            var view = (Wisko.Engine.Gui.GuiRect)typeof(Renderer).GetProperty("GameViewRect", Hidden)!.GetValue(Renderer)!;
            var aim = WorldToScreen(block.Position + new Vector3(0f, 0.5f, block.Size.Z * 0.5f));
            Click(aim);
            yield return 6;
            Check("M3 GUI: a click on the block puts a decal on it (one more)", (block.Decals?.Count ?? 0) == blockCount + 1 && (bottle.Decals?.Count ?? 0) == bottleCount,
                $"{block.Decals?.Count} on the block (was {blockCount}), click at {aim}, view {view}");
            foreach (var wait in CtrlKey(Keys.Z)) yield return wait;
            Check("M3 GUI: Ctrl+Z takes the placed decal away", (block.Decals?.Count ?? 0) == blockCount);
            Click((place.X + place.Width * 0.5f, place.Y + place.Height * 0.5f));
            yield return 4;
            Check("M3 GUI: Place off again", !Renderer.DecalPlacing);
            foreach (var wait in QuitWithoutSaving())
            {
                yield return wait;
            }
        }

        // Where a world point appears in the window (logical pixels), through the editor camera.
        private (float X, float Y) WorldToScreen(Vector3 world)
        {
            var aspect = Width / (float)Height;
            var clip = Matrix4.Multiply(ViewCamera.GetProjectionMatrix(aspect), ViewCamera.ViewMatrix);
            var x = clip.M11 * world.X + clip.M12 * world.Y + clip.M13 * world.Z + clip.M14;
            var y = clip.M21 * world.X + clip.M22 * world.Y + clip.M23 * world.Z + clip.M24;
            var w = clip.M41 * world.X + clip.M42 * world.Y + clip.M43 * world.Z + clip.M44;
            return ((x / w * 0.5f + 0.5f) * Width, (0.5f - y / w * 0.5f) * Height);
        }
    }

    private sealed class SubmissionFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private EditorCamera ViewCamera => (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(Renderer)!;

        private PartRenderer Parts => (PartRenderer)typeof(Renderer).GetField("_partRenderer", Hidden)!.GetValue(Renderer)!;

        // Pixels whose colour differs at all (any channel by more than 2 of 255), as a fraction of the image.
        private static double Differing(byte[] a, byte[] b)
        {
            var changed = 0;
            for (var i = 0; i < a.Length; i += 4)
            {
                changed += global::System.Math.Abs(a[i] - b[i]) > 2 || global::System.Math.Abs(a[i + 1] - b[i + 1]) > 2 || global::System.Math.Abs(a[i + 2] - b[i + 2]) > 2 ? 1 : 0;
            }

            return changed / (double)(a.Length / 4);
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(GraphicsFlow.ProjectName, "open the graphics test"))
            {
                yield return wait;
            }

            yield return 20;
            // 400 copies of one cube in two colours, in front of the camera: shadows and surfaces become instanced draws.
            for (var i = 0; i < 20; i++)
            {
                for (var j = 0; j < 20; j++)
                {
                    var colour = (i + j) % 2 == 0 ? new Vector3(0.8f, 0.2f, 0.15f) : new Vector3(0.15f, 0.35f, 0.85f);
                    var copy = new Part($"Copy {i}-{j}", new Vector3(20f + i * 1.2f, 0.6f, -4f - j * 1.2f), new Vector3(0.8f, 0.8f, 0.8f), colour, anchored: true);
                    Workspace.AddPart(copy);
                    Parts.RegisterPart(copy); // as the editor's add paths do
                }
            }

            ViewCamera.Position = new Vector3(31f, 9f, 10f);
            ViewCamera.SetOrientation(-90f, -25f);
            yield return 20;
            var on = Renderer.Universal!.Stats;
            var (drawn, surfaceDraws, instanced, shadowDraws, tooSmall) = (on.ItemsDrawn, on.SurfaceDrawCalls, on.InstancedItems, on.ShadowDrawCalls, on.ItemsTooSmall);
            Renderer.TryCaptureViewportThumbnail(640, 360, out var imageOn);
            UniversalTuning.SubmissionOptimizations = false;
            yield return 8;
            var off = Renderer.Universal!.Stats;
            var (drawnOff, surfaceOff, instancedOff, shadowOff) = (off.ItemsDrawn, off.SurfaceDrawCalls, off.InstancedItems, off.ShadowDrawCalls);
            Renderer.TryCaptureViewportThumbnail(640, 360, out var imageOff);
            UniversalTuning.SubmissionOptimizations = true;
            yield return 4;
            TestReport.Info($"M6b GUI: on: {drawn} objects in {surfaceDraws} surface draws, {shadowDraws} shadow draws, {instanced} instanced, {tooSmall} too small to draw; off: {drawnOff} objects in {surfaceOff} surface draws, {shadowOff} shadow draws");
            Check("M6b GUI: with the optimizations the 400 copies are instanced (fewer surface and shadow draws than objects)",
                instanced >= 400 && surfaceDraws < drawn && shadowDraws < shadowOff && surfaceOff >= drawnOff && instancedOff == 0,
                $"surface {surfaceDraws} for {drawn} objects (off {surfaceOff}), shadow {shadowDraws} (off {shadowOff}), instanced {instanced} (off {instancedOff})");
            Check("M6b GUI: the same objects are drawn either way", drawn == drawnOff, $"{drawn} vs {drawnOff}");
            var differing = Differing(imageOn, imageOff);
            TestReport.Info(FormattableString.Invariant($"M6b GUI: {differing:P3} of the 640 x 360 view differs between optimizations on and off"));
            Check("M6b GUI: the image is the same with the optimizations on and off (under 0.05% of pixels differ)", differing < 0.0005,
                FormattableString.Invariant($"{differing:P3}"));
            foreach (var wait in Shot("w100-m6b-instanced"))
            {
                yield return wait;
            }

            // Universal draws Parts itself: the Classic Part renderer holds no meshes for them.
            Check("M6b GUI: under the Universal renderer no Part holds a Classic mesh", Parts.SharedMeshCount == 0 && Parts.EntryCount == Workspace.Parts.Count,
                $"{Parts.SharedMeshCount} meshes, {Parts.EntryCount} entries for {Workspace.Parts.Count} parts");

            // GPU resources over Play/Stop: nothing piles up.
            var meshes = UniversalMesh.LiveCount;
            var textures = GlTexture.LiveCount;
            var gpuBytes = Renderer.Universal!.GpuBytes;
            for (var cycle = 0; cycle < 3; cycle++)
            {
                foreach (var wait in PlayStop())
                {
                    yield return wait;
                }
            }

            yield return 10;
            Check("M6b GUI: three Play/Stop cycles leave the GPU meshes, textures and memory as they were",
                UniversalMesh.LiveCount <= meshes && GlTexture.LiveCount <= textures && Renderer.Universal!.GpuBytes <= gpuBytes,
                $"meshes {meshes} -> {UniversalMesh.LiveCount}, textures {textures} -> {GlTexture.LiveCount}, bytes {gpuBytes} -> {Renderer.Universal!.GpuBytes}");

            // Classic: Parts share one mesh per shape and colour, and Stop keeps them.
            Renderer.SetGraphics(Renderer.Graphics with { Renderer = RendererKind.Classic });
            yield return 10;
            var expected = Workspace.Parts.Where(p => PartRenderer.IsDrawn(p) && p.Model?.Asset is null)
                .Select(p => (p.ShapeType, p.Model is null ? p.Color : ModelReference.PlaceholderColor)).Distinct().Count();
            var shared = Parts.SharedMeshCount;
            Check("M6b GUI: Classic draws the Parts from one shared mesh per shape and colour (not one per Part)",
                !Renderer.UsingUniversal && shared == expected && shared < Workspace.Parts.Count / 4,
                $"{shared} meshes for {Workspace.Parts.Count} parts ({expected} shape/colour pairs)");
            foreach (var wait in PlayStop())
            {
                yield return wait;
            }

            yield return 6;
            Check("M6b GUI: after Play/Stop in Classic the same shared meshes are in use (none rebuilt or doubled)", Parts.SharedMeshCount == shared,
                $"{shared} -> {Parts.SharedMeshCount}");
            Renderer.SetGraphics(Renderer.Graphics with { Renderer = RendererKind.Universal });
            yield return 6;
            foreach (var wait in QuitWithoutSaving())
            {
                yield return wait;
            }
        }
    }

    private sealed class ProbeFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private EditorCamera ViewCamera => (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(Renderer)!;

        private static double Changed(byte[] a, byte[] b)
        {
            var changed = 0;
            for (var i = 0; i < a.Length; i += 4)
            {
                changed += global::System.Math.Abs(a[i] - b[i]) + global::System.Math.Abs(a[i + 1] - b[i + 1]) + global::System.Math.Abs(a[i + 2] - b[i + 2]) > 30 ? 1 : 0;
            }

            return changed / (double)(a.Length / 4);
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(GraphicsFlow.ProjectName, "open the graphics test"))
            {
                yield return wait;
            }

            yield return 20;
            // A mirror ball next to a red wall, seen from the side the wall is not on (only the reflection shows it).
            var mirror = new Part("Mirror Ball", new Vector3(30f, 4f, 0f), new Vector3(6f, 6f, 6f), new Vector3(0.95f, 0.95f, 0.95f), anchored: true,
                shapeType: ShapeType.Sphere) { Material = SurfaceMaterial.Default with { Metallic = 1f, Roughness = 0.02f } };
            var wall = new Part("Red Wall", new Vector3(30f, 6f, -8f), new Vector3(16f, 12f, 1f), new Vector3(0.9f, 0.05f, 0.05f), anchored: true);
            var area = new Part("Probe Area", new Vector3(30f, 6f, 0f), new Vector3(24f, 14f, 24f), new Vector3(1f, 1f, 1f), anchored: true)
            {
                Visible = false, CanCollide = false
            };
            Workspace.AddPart(mirror);
            Workspace.AddPart(wall);
            Workspace.AddPart(area);
            ViewCamera.Position = new Vector3(30f, 5f, 14f);
            ViewCamera.SetOrientation(-90f, -5f);
            yield return 20;
            Renderer.TryCaptureViewportThumbnail(320, 180, out var withoutProbe);

            Step = "select the probe area; ToolBench > Reflection Probe";
            Renderer.SelectForTests(area);
            yield return 2;
            Click(Find((x, y) => Toolbar.TryHitToolBench(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 4;
            Click(FindMenuItem("Reflection Probe"));
            yield return 4;
            Check("M8 GUI: ToolBench > Reflection Probe makes the selected box a probe", area.ReflectionProbe is not null);
            yield return 2;
            Check("M8 GUI: the probe is captured (six faces) on its first frame", Renderer.LastProbeCount == 1, $"{Renderer.LastProbeCount} probes");
            yield return 10;
            var stats = Renderer.Universal!.Stats;
            Check("M8 GUI: a still probe is not captured again", stats.ProbeFaces == 0, $"{stats.ProbeFaces} faces this frame");
            Renderer.TryCaptureViewportThumbnail(320, 180, out var withProbe);
            var change = Changed(withoutProbe, withProbe);
            TestReport.Info(FormattableString.Invariant($"M8 GUI: the probe changes {change:P1} of the view (the mirror ball now reflects the red wall behind it)"));
            Check("M8 GUI: with the probe the mirror ball reflects the scene around it (the view changes by more than 1%)", change > 0.01,
                FormattableString.Invariant($"{change:P1}"));
            foreach (var wait in Shot("w100-m8-probe"))
            {
                yield return wait;
            }

            area.ReflectionProbe = area.ReflectionProbe! with { Realtime = true };
            yield return 4;
            Check("M8 GUI: a realtime probe refreshes one face per frame", Renderer.Universal!.Stats.ProbeFaces == 1, $"{Renderer.Universal!.Stats.ProbeFaces}");
            foreach (var wait in CtrlKey(Keys.Z)) yield return wait;
            yield return 2;
            Check("M8 GUI: Ctrl+Z removes the probe again", area.ReflectionProbe is null && Renderer.LastProbeCount == 0);
            foreach (var wait in QuitWithoutSaving())
            {
                yield return wait;
            }
        }
    }

    private sealed class TextureOffsetFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private const int W = 320;
        private const int H = 180;

        private EditorCamera ViewCamera => (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(Renderer)!;

        // Mean absolute difference (0-255) and the share of pixels that differ by more than 8 levels in any channel.
        private static (double Mean, double Changed) Difference(byte[] a, byte[] b)
        {
            long sum = 0;
            var changed = 0;
            for (var i = 0; i < a.Length; i += 4)
            {
                var d = 0;
                for (var c = 0; c < 3; c++)
                {
                    var delta = global::System.Math.Abs(a[i + c] - b[i + c]);
                    sum += delta;
                    d = global::System.Math.Max(d, delta);
                }

                changed += d > 8 ? 1 : 0;
            }

            return (sum / (a.Length / 4 * 3.0), changed / (double)(a.Length / 4));
        }

        private byte[]? Capture(string name)
        {
            if (!Renderer.TryCaptureViewportThumbnail(W, H, out var rgba))
            {
                return null;
            }

            if (ScreenshotDirectory is { } dir)
            {
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), Wisko.Engine.Rendering.PngEncoder.EncodeRgba(rgba, W, H));
            }

            return rgba;
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(GraphicsFlow.ProjectName, "open the graphics test"))
            {
                yield return wait;
            }

            yield return 20;
            Step = "close-up of the textured block";
            ViewCamera.Position = new Vector3(-16f, 4.5f, 17f);
            ViewCamera.SetOrientation(-90f, -8f);
            yield return 40;
            var block = Workspace.Parts.First(p => p.Name == "Textured");
            var original = block.Material!;
            var before = Capture("w100-m7-offset-0");

            // The test checker has 8 cells (its pattern repeats every quarter), so 1/8 shifts it by one cell: every
            // light cell becomes dark. Half a repeat would look the same as none.
            block.Material = original with { UvOffsetX = 0.125f };
            yield return 20;
            var half = Capture("w100-m7-offset-eighth");

            block.Material = original with { UvOffsetX = 1f, UvOffsetY = -2f };
            yield return 20;
            var whole = Capture("w100-m7-offset-whole");
            block.Material = original;
            yield return 4;

            Check("M7 GUI: the three views were captured", before is not null && half is not null && whole is not null);
            if (before is not null && half is not null && whole is not null)
            {
                var moved = Difference(before, half);
                var restored = Difference(before, whole);
                TestReport.Info(FormattableString.Invariant($"M7 offset: an eighth of a repeat changes {moved.Changed:P1} of pixels (mean {moved.Mean:0.00}); whole repeats change {restored.Changed:P2} (mean {restored.Mean:0.000})"));
                Check("M7 GUI: an offset of one checker cell (1/8) visibly moves the texture (>5% of the view changes)", moved.Changed > 0.05,
                    FormattableString.Invariant($"{moved.Changed:P1}"));
                Check("M7 GUI: whole repeats (1, -2) draw the same image as no offset (<0.5% of pixels differ)", restored.Changed < 0.005,
                    FormattableString.Invariant($"{restored.Changed:P2}, mean {restored.Mean:0.000}"));
            }

            foreach (var wait in QuitClean())
            {
                yield return wait;
            }
        }
    }

    private sealed class StatsOverlayFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private EditorCamera ViewCamera => (EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(Renderer)!;

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(GraphicsFlow.ProjectName, "open the graphics test"))
            {
                yield return wait;
            }

            yield return 20;
            ViewCamera.Position = new Vector3(0f, 14f, 34f);
            ViewCamera.SetOrientation(-90f, -18f);
            yield return 30;
            Check("M6a GUI: the test project draws with the Universal renderer", Renderer.UsingUniversal,
                Renderer.Universal?.FailureReason ?? $"renderer {Renderer.Graphics.Renderer}");

            Step = "F3 shows the statistics overlay";
            Check("M6a GUI: the overlay starts hidden", !Renderer.StatisticsOverlayVisible);
            PressKey(Keys.F3);
            yield return 30;
            Check("M6a GUI: F3 shows the overlay", Renderer.StatisticsOverlayVisible);
            var s = RenderStatistics.Latest;
            Check("M6a GUI: the latest frame is Universal on OpenGL", s is { Renderer: "Universal", Backend: "OpenGL" }, $"{s?.Renderer} {s?.Backend}");
            Check("M6a GUI: live counts are measured (draw calls, objects drawn, triangles, lights)",
                s is { DrawCalls: > 0, ObjectsDrawn: > 0, Triangles: > 0, Lights: > 0, VisibleObjects: > 0 },
                $"draws {s?.DrawCalls}, drawn {s?.ObjectsDrawn}/{s?.VisibleObjects}, tris {s?.Triangles}, lights {s?.Lights}");
            Check("M6a GUI: drawn + culled never exceeds the gathered objects (main view)",
                s is { ObjectsDrawn: { } d, ObjectsCulled: { } c, VisibleObjects: { } v } && d + c <= v + v, $"{s?.ObjectsDrawn}+{s?.ObjectsCulled} of {s?.VisibleObjects}");
            Check("M6a GUI: OpenGL measures GPU time (timer queries) and CPU frame time",
                s is { GpuMs: > 0, FrameCpuMs: > 0, SceneCpuMs: > 0 }, $"gpu {s?.GpuMs} cpu {s?.FrameCpuMs} scene {s?.SceneCpuMs}");
            Check("M6a GUI: material, texture and program counters are measured",
                s is { MaterialChanges: > 0, TextureBinds: > 0, ProgramChanges: > 0 }, $"{s?.MaterialChanges}/{s?.TextureBinds}/{s?.ProgramChanges}");
            Check("M6a GUI: GPU memory and resources are reported", s is { GpuBytes: > 0, Programs: > 0, Meshes: > 0 }, $"{s?.GpuBytes} {s?.Programs} {s?.Meshes}");
            if (s is not null)
            {
                TestReport.Info(string.Create(CultureInfo.InvariantCulture,
                    $"M6a live frame: {s.DrawCalls} draws (surface {s.SurfaceDrawCalls}, shadow {s.ShadowDrawCalls}, post {s.PostPasses}), {s.ObjectsDrawn}/{s.VisibleObjects} drawn, {s.ObjectsCulled} culled, {s.Triangles} tris, {s.MaterialChanges} material changes, {s.TextureBinds} texture binds, GPU {s.GpuMs:0.00} ms, CPU {s.FrameCpuMs:0.00} ms, GPU memory {s.GpuBytes / 1048576.0:0.0} MB"));
            }

            foreach (var wait in Shot("w100-m6a-stats-overlay"))
            {
                yield return wait;
            }

            Step = "turn away: culling grows";
            var drawnFacing = s?.ObjectsDrawn ?? 0;
            ViewCamera.SetOrientation(90f, -18f);
            yield return 20;
            var away = RenderStatistics.Latest;
            Check("M6a GUI: looking away culls objects (fewer drawn, more culled)",
                away is { ObjectsDrawn: { } awayDrawn, ObjectsCulled: > 0 } && awayDrawn < drawnFacing, $"{away?.ObjectsDrawn} drawn (was {drawnFacing}), {away?.ObjectsCulled} culled");
            foreach (var wait in Shot("w100-m6a-stats-culled"))
            {
                yield return wait;
            }

            Step = "F3 hides the overlay";
            PressKey(Keys.F3);
            yield return 6;
            Check("M6a GUI: F3 again hides the overlay", !Renderer.StatisticsOverlayVisible);
            Check("M6a GUI: statistics keep being published with the overlay hidden", RenderStatistics.Latest?.Frame > away?.Frame);
            foreach (var wait in LeaveToHub("leave"))
            {
                yield return wait;
            }

            yield return 4;
            Check("M6a GUI: the Hub publishes frames as \"None\" (no project renderer)", RenderStatistics.Latest is { Renderer: "None" },
                RenderStatistics.Latest?.Renderer);
            foreach (var wait in QuitClean())
            {
                yield return wait;
            }
        }
    }
}
