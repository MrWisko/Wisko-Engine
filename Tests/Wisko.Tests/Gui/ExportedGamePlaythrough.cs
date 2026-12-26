using System.Reflection;
using System.Runtime.Versioning;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.GraphicsLibraryFramework;
using Wisko.Engine.Core;
using Wisko.Engine.Input;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering;
using Wisko.Engine.Runtime;
using EngineGui = Wisko.Engine.Gui;

namespace Wisko.Tests.Gui;

/// <summary>
/// --play-exported &lt;game folder&gt; &lt;work folder&gt;: a scripted playthrough of an exported driving game (made for Poly
/// Metropolitan, Game Export V1 §17). It runs the exported game's own Content folder with the engine's GameApplication
/// in this process (the same Wisko.Engine as the game's Runtime folder; the host is the test runner, not the game's
/// .exe) and plays it like a person at the keyboard: Enter to drive, W held to drive off, A + Space for a slide, the
/// camera (C), map (M), minimap (N), HUD (U), headlights (H) and pause (P) keys, then closes the window. A second
/// session checks that the first one's save is read back. Player data goes to the work folder, never the real one.
/// What it proves and what it does not is written in POLY-METROPOLITAN-EXPORT-REPORT.md.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class ExportedGamePlaythrough
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    /// <param name="deleteOncePlaying">Diagnostics only: a file under the game folder to delete once the game plays (a
    /// game folder changed under a running game, as when it is uninstalled or deleted while it runs).</param>
    /// <param name="guiSession">Also a third session for the Lua &amp; GUI V1 integration copy (--gui): its menus by keyboard
    /// navigation, its pause menu's switches and dropdown by mouse, with screenshots in the work folder.</param>
    public static int Run(string gameFolder, string work, string? deleteOncePlaying = null, bool guiSession = false)
    {
        var report = new TestReport();
        var content = Path.Combine(gameFolder, "Content");
        var manifest = GameManifest.Load(Path.Combine(content, GameManifest.FileName), out var problem);
        if (manifest is null)
        {
            Console.Error.WriteLine($"Not an exported game: {problem}");
            return 2;
        }

        var playerData = PlayerDataPaths.For(manifest.GameId, Path.Combine(work, "PlayerData"));
        if (!playerData.TryCreate(out var error))
        {
            Console.Error.WriteLine($"Player data folder: {error}");
            return 2;
        }

        using var awake = DisplayConditions.KeepAwake();
        var conditions = DisplayConditions.Inspect();
        TestReport.Info(conditions.ToString());
        var gameFiles = Export.GameExportChecks.HashFolder(gameFolder);

        // The game must run this build's engine: a game exported with a stale runtime would otherwise be validated
        // as if it were the current code.
        var gameEngine = Path.Combine(gameFolder, "Runtime", "Wisko.Engine.dll");
        var thisEngine = typeof(GameManifest).Assembly.Location;
        report.Check("Runtime identity: the game's engine is this build's engine (not a stale runtime)",
            File.Exists(gameEngine) && Wisko.Engine.Export.PlayerRuntimeTemplate.Sha256Of(gameEngine) == Wisko.Engine.Export.PlayerRuntimeTemplate.Sha256Of(thisEngine),
            File.Exists(gameEngine) ? $"game {Wisko.Engine.Export.PlayerRuntimeTemplate.Sha256Of(gameEngine)[..12]}, this build {Wisko.Engine.Export.PlayerRuntimeTemplate.Sha256Of(thisEngine)[..12]}" : "no Runtime\\Wisko.Engine.dll");

        report.Section($"Playthrough 1: {manifest.Name} (drive, keys, save, quit)", () =>
        {
            var deleted = deleteOncePlaying is null ? null : Path.GetFullPath(Path.Combine(gameFolder, deleteOncePlaying));
            var (log, flow) = Play(gameFolder, content, manifest, playerData, new FirstSession(deleted));
            Common(report, log, flow, "session 1");
            report.Check("Session 1: the game saved into the player's own Saves folder",
                Directory.Exists(playerData.Saves) && Directory.EnumerateFiles(playerData.Saves).Any(),
                string.Join(", ", Directory.Exists(playerData.Saves) ? Directory.EnumerateFiles(playerData.Saves).Select(Path.GetFileName) : []));
            report.Check("Session 1: Enter started driving (the game logged the drive)", log.Contains("[Velocity] drive", StringComparison.Ordinal), Excerpt(log, "[Velocity] drive"));
            report.Check("Session 1: holding W drove the car (the camera followed it more than 5 m)", flow.Moved > 5f, $"{flow.Moved:0.0} m");
            report.Check($"Session 1: a {FirstSession.CruiseSeconds} s drive through the city with steering covered more than 100 m without a script error",
                flow.Cruised >= FirstSession.CruiseSeconds && flow.CruiseDistance > 100f && !log.Contains("[Lua] Error", StringComparison.Ordinal),
                $"{flow.Cruised:0} s, {flow.CruiseDistance:0} m, backed out {flow.Unstuck} time(s)");
            report.Check("Session 1: the slide (A + Space) and the camera, map, minimap, HUD, headlight and pause keys ran without a script error",
                flow.KeysPressed >= 8 && !log.Contains("[Lua] Error", StringComparison.Ordinal), $"{flow.KeysPressed} keys");
        });

        report.Section($"Playthrough 2: {manifest.Name} (the save is read back)", () =>
        {
            // Progress between the sessions, as playing would make it: the profile's credits. The second session must
            // start with exactly them, which only reading the player's own save can give.
            const int credits = 31337;
            var profile = Directory.Exists(playerData.Saves) ? Directory.EnumerateFiles(playerData.Saves, "*.json").FirstOrDefault() : null;
            var changed = false;
            if (profile is not null && System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(profile)) is System.Text.Json.Nodes.JsonObject save
                && save["data"] is System.Text.Json.Nodes.JsonObject data && data.ContainsKey("Credits"))
            {
                data["Credits"] = credits;
                File.WriteAllText(profile, save.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                changed = true;
            }

            report.Check("Session 2: the first session's profile save holds the credits", changed, profile ?? "no save");
            var (log, flow) = Play(gameFolder, content, manifest, playerData, new SecondSession());
            Common(report, log, flow, "session 2");
            report.Check("Session 2: Escape belongs to the game: it neither quits nor leaves the game", flow.EscapeKeptPlaying);
            report.Check("Session 2: F11 switches to fullscreen and back", flow.FullscreenRoundTrip);
            report.Check("Session 2: the window can be resized while the game plays (frames keep coming at the new size)",
                flow.ResizedTo == new OpenTK.Mathematics.Vector2i(1024, 600) && flow.ResizeFrames > 30, $"{flow.ResizedTo.X}x{flow.ResizedTo.Y}, {flow.ResizeFrames} frames in 1.5 s");
            report.Check($"Session 2: the save was read back (the game starts with the saved {credits} credits)",
                log.Contains($"credits {credits} ", StringComparison.Ordinal) && !log.Contains("could not read", StringComparison.OrdinalIgnoreCase),
                Excerpt(log, "[Velocity] ready"));
        });

        if (guiSession)
        {
            report.Section($"Playthrough 3: {manifest.Name} (the Lua & GUI V1 menus: navigation, switches and a dropdown)", () =>
            {
                var shots = Path.Combine(work, "Screenshots");
                Directory.CreateDirectory(shots);
                var before = ProfileSettings(playerData);
                var flow = new GuiSession(shots);
                var (log, _) = Play(gameFolder, content, manifest, playerData, flow);
                var after = ProfileSettings(playerData);
                report.Check("GUI session: the game reached Play and every scripted step ran", flow.Failure is null && flow.Finished, flow.Failure ?? flow.Step);
                report.Check("GUI session: no script errors in the log", !log.Contains("[Lua] Error", StringComparison.Ordinal), Excerpt(log, "[Lua] Error"));
                report.Check("GUI session: the main menu has navigation on, with DRIVE selected", flow.MenuFocus == "DriveButton", flow.MenuFocus ?? "nothing selected");
                report.Check("GUI session: Enter on DRIVE started driving", log.Contains("[Velocity] drive", StringComparison.Ordinal), Excerpt(log, "[Velocity] drive"));
                report.Check("GUI session: P opens the pause menu with navigation on Resume", flow.PauseFocus == "Resume", flow.PauseFocus ?? "nothing selected");
                report.Check("GUI session: Down moves the pause menu's selection to the next item, Up back to Resume",
                    flow.PauseFocusAfterDown is { } down && down != "Resume" && flow.PauseFocusAfterUp == "Resume", $"{flow.PauseFocusAfterDown} / {flow.PauseFocusAfterUp}");
                report.Check("GUI session: clicking the Car damage switch flips it, and the profile save follows",
                    flow.DamageSwitched && before.Damage is { } d0 && after.Damage is { } d1 && d0 != d1, $"switch {flow.DamageSwitched}, save {before.Damage} -> {after.Damage}");
                report.Check("GUI session: clicking the Traffic and people switch runs the game's own setting (logged)",
                    flow.TrafficSwitched && log.Contains("[Velocity] setting Traffic", StringComparison.Ordinal), Excerpt(log, "[Velocity] setting Traffic"));
                report.Check("GUI session: clicking the Weather dropdown opens its list", flow.DropdownOpened);
                report.Check("GUI session: clicking another weather in the list chooses it, and the game applies it (logged)",
                    flow.PickedWeather is { } weather && flow.WeatherShown == weather && log.Contains("[Velocity] setting Weather " + weather, StringComparison.Ordinal),
                    $"{flow.PickedWeather} / shown {flow.WeatherShown}; {Excerpt(log, "[Velocity] setting Weather")}");
                report.Check("GUI session: P resumes driving with the pause menu hidden", flow.Resumed);
                TestReport.Info($"GUI session screenshots: {shots}");
            });
        }

        report.Check("Isolation: playing wrote nothing into the game folder", Export.GameExportChecks.HashFolder(gameFolder).SequenceEqual(gameFiles));
        return report.PrintSummary() ? 0 : 1;
    }

    // The profile save's settings (Poly Metropolitan's MetroProfile.json: { "data": { "Settings": { ... } } }).
    private static (bool? Damage, string? Weather) ProfileSettings(PlayerDataPaths playerData)
    {
        var profile = Directory.Exists(playerData.Saves) ? Directory.EnumerateFiles(playerData.Saves, "*.json").FirstOrDefault() : null;
        if (profile is null || System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(profile)) is not System.Text.Json.Nodes.JsonObject save
            || save["data"]?["Settings"] is not System.Text.Json.Nodes.JsonObject settings)
        {
            return (null, null);
        }

        return (settings["Damage"]?.GetValue<bool>(), settings["Weather"]?.GetValue<string>());
    }

    private static void Common(TestReport report, string log, Session flow, string label)
    {
        report.Check($"{label.ToUpperInvariant()[0]}{label[1..]}: the game reached Play and every scripted step ran", flow.Failure is null && flow.Finished, flow.Failure ?? flow.Step);
        report.Check($"{label.ToUpperInvariant()[0]}{label[1..]}: no script errors in the log", !log.Contains("[Lua] Error", StringComparison.Ordinal), Excerpt(log, "[Lua] Error"));
        foreach (var system in new[] { "city:", "traffic:", "people:", "activities:", "minimap:", "ambience:", "ready" })
        {
            report.Check($"{label.ToUpperInvariant()[0]}{label[1..]}: the game's {system.TrimEnd(':')} system started", log.Contains("[Velocity] " + system, StringComparison.Ordinal),
                Excerpt(log, "[Velocity] " + system));
        }
    }

    private static string Excerpt(string log, string marker)
    {
        var line = log.Split('\n').FirstOrDefault(l => l.Contains(marker, StringComparison.Ordinal));
        return line is null ? "(not in the log)" : line.Trim().Length > 220 ? line.Trim()[..220] : line.Trim();
    }

    private static (string Log, Session Flow) Play(string gameFolder, string content, GameManifest manifest, PlayerDataPaths playerData, Session flow)
    {
        var tee = GuiSmokeTest.ConsoleTee.Start();
        try
        {
            using var game = new GameApplication(new GameLaunch
            {
                GameFolder = gameFolder,
                ContentFolder = content,
                Manifest = manifest,
                PlayerData = playerData
            });
            flow.Attach(game);
            game.Run();
        }
        catch (Exception ex)
        {
            flow.Fail($"the game threw {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            tee.Stop();
        }

        return (tee.Text, flow);
    }

    /// <summary>A scripted session: steps yielding how many frames to wait; keys held through the window's keyboard state.</summary>
    private abstract class Session
    {
        private const int MaxFrames = 60 * 240;
        private readonly MethodInfo _setKeyState = typeof(KeyboardState).GetMethod("SetKeyState", Hidden)!;
        private readonly List<Keys> _tapped = [];
        private IEnumerator<int>? _steps;
        private GameApplication _game = null!;
        private EngineWindow _window = null!;
        private int _frames;
        private int _wait;

        public string Step { get; protected set; } = "start";

        public string? Failure { get; private set; }

        public bool Finished { get; private set; }

        public float Moved { get; protected set; }

        public int KeysPressed { get; protected set; }

        public double Cruised { get; protected set; }

        public float CruiseDistance { get; protected set; }

        public int Unstuck { get; protected set; }

        public bool EscapeKeptPlaying { get; protected set; }

        public bool FullscreenRoundTrip { get; protected set; }

        public OpenTK.Mathematics.Vector2i ResizedTo { get; protected set; }

        public int ResizeFrames { get; protected set; }

        protected EngineWindow Window => _window;

        protected GameApplication Game => _game;

        protected int Frames => _frames;

        protected Renderer Renderer => (Renderer)typeof(GameApplication).GetField("_renderer", Hidden)!.GetValue(_game)!;

        protected bool Playing => typeof(GameApplication).GetField("_phase", Hidden)!.GetValue(_game)!.ToString() == "Playing";

        protected Vector3 CameraPosition => ((Wisko.Engine.Rendering.EditorCamera)typeof(Renderer).GetField("_camera", Hidden)!.GetValue(Renderer)!).Position;

        protected InputManager Input => (InputManager)typeof(GameApplication).GetField("_input", Hidden)!.GetValue(_game)!;

        /// <summary>The game's live GUI while it plays (null before Play).</summary>
        protected EngineGui.GuiRuntime? GuiRuntime =>
            ((Wisko.Engine.Editor.PlayModeController)typeof(Renderer).GetField("_playMode", Hidden)!.GetValue(Renderer)!).Gui;

        protected EngineGui.GuiRect GameView => (EngineGui.GuiRect)typeof(Renderer).GetProperty("GameViewRect", Hidden)!.GetValue(Renderer)!;

        protected EngineGui.GuiElement? Named(string name) => GuiRuntime?.Document.Elements.FirstOrDefault(e => e.Name == name && Shown(e));

        // Visible, and every element it is inside too.
        private static bool Shown(EngineGui.GuiElement element)
        {
            for (EngineGui.GuiNode? node = element; node is EngineGui.GuiElement current; node = current.Parent)
            {
                if (!current.Visible)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Where an element is on screen now (its laid-out rectangle), or null when it is not laid out.</summary>
        protected EngineGui.GuiRect? RectOf(EngineGui.GuiElement element) =>
            GuiRuntime is { } gui && gui.Layout.TryGet(element.Id, out var entry) ? entry.Rect : null;

        /// <summary>The navigation selection's label: a button's text, or the first Text inside it, else its name.</summary>
        protected string? FocusLabel()
        {
            if (GuiRuntime is not { NavigationFocusId: { } id } gui || gui.Document.Find(id) is not { } element)
            {
                return null;
            }

            var text = element is EngineGui.GuiButton { Text.Length: > 0 } button ? button.Text
                : element.Children.OfType<EngineGui.GuiText>().FirstOrDefault()?.Text;
            return string.IsNullOrEmpty(text) || element.Name == "DriveButton" ? element.Name : text;
        }

        /// <summary>A key as the window delivers it: the key event (which GUI navigation reads) and the key state for one
        /// frame (which scripts read). <see cref="Tap"/> alone sets only the state.</summary>
        protected void Press(Keys key)
        {
            Input.OnKeyDown(key, 0, 0, false);
            Tap(key);
        }

        /// <summary>A left click like a mouse: move there, press, release on a later frame.</summary>
        protected IEnumerable<int> ClickAt(float x, float y)
        {
            Input.OnMouseMove(0d, 0d, x, y);
            yield return 3;
            Input.OnMouseButton(OpenTK.Windowing.GraphicsLibraryFramework.MouseButton.Left, true, x, y);
            yield return 3;
            Input.OnMouseButton(OpenTK.Windowing.GraphicsLibraryFramework.MouseButton.Left, false, x, y);
            yield return 6;
        }

        protected IEnumerable<int> Shot(string folder, string name)
        {
            yield return 2;
            WindowCapture.SaveGlFrontBuffer(Path.Combine(folder, name + ".png"), Window.FramebufferSize.X, Window.FramebufferSize.Y);
            yield return 1;
        }

        public void Attach(GameApplication game)
        {
            _game = game;
            _window = (EngineWindow)typeof(GameApplication).GetField("_window", Hidden)!.GetValue(game)!;
            _window.UpdateFrame += OnFrame;
        }

        public void Fail(string reason)
        {
            Failure ??= reason;
            _window?.Close();
        }

        protected abstract IEnumerable<int> Steps();

        protected void Hold(Keys key, bool down) => _setKeyState.Invoke(_window.KeyboardState, [key, down]);

        protected void Tap(Keys key)
        {
            Hold(key, true);
            _tapped.Add(key);
            KeysPressed++;
        }

        protected IEnumerable<int> WaitUntilPlaying()
        {
            Step = "wait for Play";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!Playing && clock.Elapsed.TotalSeconds < 90)
            {
                yield return 10;
            }

            if (!Playing)
            {
                throw new InvalidOperationException("the game did not reach Play in 90 s");
            }

            yield return 60;
        }

        protected static IEnumerable<int> Seconds(double seconds)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                yield return 1;
            }
            while (clock.Elapsed.TotalSeconds < seconds);
        }

        protected void Close()
        {
            Step = "close the window";
            Finished = true;
            _window.Close();
        }

        private void OnFrame(FrameEventArgs args)
        {
            foreach (var key in _tapped)
            {
                Hold(key, false);
            }

            _tapped.Clear();
            if (++_frames > MaxFrames)
            {
                Fail($"timed out at step \"{Step}\"");
                return;
            }

            if (_wait > 0)
            {
                _wait--;
                return;
            }

            if (Finished || Failure is not null)
            {
                return;
            }

            try
            {
                _steps ??= Steps().GetEnumerator();
                if (_steps.MoveNext())
                {
                    _wait = _steps.Current;
                }
            }
            catch (Exception ex)
            {
                Fail($"step \"{Step}\": {ex.Message}");
            }
        }
    }

    private sealed class FirstSession(string? deleteOncePlaying) : Session
    {
        public const int CruiseSeconds = 30;

        protected override IEnumerable<int> Steps()
        {
            foreach (var wait in WaitUntilPlaying())
            {
                yield return wait;
            }

            if (deleteOncePlaying is not null)
            {
                Step = $"delete {deleteOncePlaying} (diagnostics)";
                File.Delete(deleteOncePlaying);
                Console.WriteLine($"[Playthrough] Deleted {deleteOncePlaying} while the game plays (diagnostics)");
            }

            Step = "Enter: drive";
            Tap(Keys.Enter);
            foreach (var wait in Seconds(3))
            {
                yield return wait;
            }

            Step = "hold W: drive off";
            var start = CameraPosition;
            Hold(Keys.W, true);
            foreach (var wait in Seconds(5))
            {
                yield return wait;
            }

            Moved = (CameraPosition - start).Length;
            Step = "A + Space: a slide";
            Hold(Keys.A, true);
            Hold(Keys.Space, true);
            foreach (var wait in Seconds(2))
            {
                yield return wait;
            }

            Hold(Keys.Space, false);
            Hold(Keys.A, false);

            // A drive through the city: throttle held, a short steer one way then the other every few seconds; when the
            // car is stuck (against a building, say), it backs out with the wheel turned, as a player would.
            Step = "cruise: W with steering";
            var cruise = System.Diagnostics.Stopwatch.StartNew();
            var from = CameraPosition;
            var turns = 0;
            while (cruise.Elapsed.TotalSeconds < CruiseSeconds)
            {
                var steer = turns++ % 2 == 0 ? Keys.D : Keys.A;
                Hold(steer, true);
                foreach (var wait in Seconds(0.4))
                {
                    yield return wait;
                }

                Hold(steer, false);
                foreach (var wait in Seconds(2.6))
                {
                    yield return wait;
                }

                var step = (CameraPosition - from).Length;
                CruiseDistance += step;
                from = CameraPosition;
                if (step < 3f && cruise.Elapsed.TotalSeconds < CruiseSeconds)
                {
                    Step = "cruise: stuck, back out";
                    Unstuck++;
                    Hold(Keys.W, false);
                    Hold(Keys.S, true);
                    Hold(steer, true);
                    foreach (var wait in Seconds(1.8))
                    {
                        yield return wait;
                    }

                    Hold(steer, false);
                    Hold(Keys.S, false);
                    Hold(Keys.W, true);
                    CruiseDistance += (CameraPosition - from).Length;
                    from = CameraPosition;
                    Step = "cruise: W with steering";
                }
            }

            Cruised = cruise.Elapsed.TotalSeconds;
            Hold(Keys.W, false);
            foreach (var key in new[] { Keys.C, Keys.C, Keys.M, Keys.M, Keys.N, Keys.N, Keys.U, Keys.U, Keys.H, Keys.H })
            {
                Step = $"key {key}";
                Tap(key);
                yield return 30;
            }

            Step = "P: pause and resume";
            Tap(Keys.P);
            yield return 60;
            Tap(Keys.P);
            yield return 60;
            Close();
        }
    }

    private sealed class SecondSession : Session
    {
        protected override IEnumerable<int> Steps()
        {
            foreach (var wait in WaitUntilPlaying())
            {
                yield return wait;
            }

            foreach (var wait in Seconds(2))
            {
                yield return wait;
            }

            // Lifecycle (spec section 10): Escape belongs to the game; F11 into fullscreen and back; a resized window.
            Step = "Escape: the game keeps running";
            Tap(Keys.Escape);
            foreach (var wait in Seconds(1.5))
            {
                yield return wait;
            }

            EscapeKeptPlaying = Playing && !Window.IsExiting;
            Step = "F11: fullscreen";
            Tap(Keys.F11);
            foreach (var wait in Seconds(2))
            {
                yield return wait;
            }

            var fullscreen = (bool)typeof(GameApplication).GetField("_fullscreen", Hidden)!.GetValue(Game)!;
            Step = "F11: back to the window";
            Tap(Keys.F11);
            foreach (var wait in Seconds(2))
            {
                yield return wait;
            }

            FullscreenRoundTrip = fullscreen && !(bool)typeof(GameApplication).GetField("_fullscreen", Hidden)!.GetValue(Game)!;
            Step = "resize the window";
            var before = Window.ClientSize;
            Window.ClientSize = new OpenTK.Mathematics.Vector2i(1024, 600);
            var framesBefore = Frames;
            foreach (var wait in Seconds(1.5))
            {
                yield return wait;
            }

            ResizedTo = Window.ClientSize;
            ResizeFrames = Frames - framesBefore;
            Window.ClientSize = before;
            foreach (var wait in Seconds(1))
            {
                yield return wait;
            }

            Close();
        }
    }

    /// <summary>
    /// The Lua &amp; GUI V1 integration copy's menus, as a player uses them: the main menu by keyboard navigation (DRIVE
    /// selected, Enter), then the pause menu (P) with navigation on Resume (Down / Up), its Car damage and Traffic switches
    /// and its Weather dropdown clicked with the mouse, then P to drive on. Screenshots of each screen.
    /// </summary>
    private sealed class GuiSession(string shots) : Session
    {
        public string? MenuFocus { get; private set; }

        public string? PauseFocus { get; private set; }

        public string? PauseFocusAfterDown { get; private set; }

        public string? PauseFocusAfterUp { get; private set; }

        public bool DamageSwitched { get; private set; }

        public bool TrafficSwitched { get; private set; }

        public bool DropdownOpened { get; private set; }

        public string? PickedWeather { get; private set; }

        public string? WeatherShown { get; private set; }

        public bool Resumed { get; private set; }

        protected override IEnumerable<int> Steps()
        {
            foreach (var wait in WaitUntilPlaying())
            {
                yield return wait;
            }

            foreach (var wait in Seconds(2))
            {
                yield return wait;
            }

            Step = "main menu";
            MenuFocus = FocusLabel();
            foreach (var wait in Shot(shots, "1-main-menu"))
            {
                yield return wait;
            }

            Step = "Enter: drive";
            Press(Keys.Enter);
            foreach (var wait in Seconds(4))
            {
                yield return wait;
            }

            foreach (var wait in Shot(shots, "2-hud"))
            {
                yield return wait;
            }

            Step = "P: pause";
            Press(Keys.P);
            foreach (var wait in Seconds(1))
            {
                yield return wait;
            }

            PauseFocus = FocusLabel();
            foreach (var wait in Shot(shots, "3-pause-menu"))
            {
                yield return wait;
            }

            // Navigation (the main menu has one button, DRIVE; the pause menu has several).
            Step = "Down / Up in the pause menu";
            Press(Keys.Down);
            foreach (var wait in Seconds(0.4))
            {
                yield return wait;
            }

            PauseFocusAfterDown = FocusLabel();
            Press(Keys.Up);
            foreach (var wait in Seconds(0.4))
            {
                yield return wait;
            }

            PauseFocusAfterUp = FocusLabel();

            // Switches: one click each.
            foreach (var name in new[] { "DamageSwitch", "TrafficSwitch" })
            {
                Step = $"click {name}";
                var toggle = Named(name) as EngineGui.GuiToggle ?? throw new InvalidOperationException($"the pause menu has no {name}");
                var was = toggle.Checked;
                var rect = RectOf(toggle) ?? throw new InvalidOperationException($"{name} is not laid out");
                foreach (var wait in ClickAt(rect.X + rect.Width * 0.5f, rect.Y + rect.Height * 0.5f))
                {
                    yield return wait;
                }

                foreach (var wait in Seconds(0.5))
                {
                    yield return wait;
                }

                if (name == "DamageSwitch")
                {
                    DamageSwitched = toggle.Checked != was;
                }
                else
                {
                    TrafficSwitched = toggle.Checked != was;
                }
            }

            // The Weather dropdown: open it, then click another weather in its list.
            Step = "open the Weather dropdown";
            var dropdown = Named("WeatherChoice") as EngineGui.GuiDropdown ?? throw new InvalidOperationException("the pause menu has no WeatherChoice");
            var box = RectOf(dropdown) ?? throw new InvalidOperationException("WeatherChoice is not laid out");
            foreach (var wait in ClickAt(box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f))
            {
                yield return wait;
            }

            DropdownOpened = GuiRuntime?.OpenDropdownId == dropdown.Id;
            foreach (var wait in Shot(shots, "4-weather-list"))
            {
                yield return wait;
            }

            if (DropdownOpened)
            {
                var (list, row, visible) = EngineGui.GuiWidgetGeometry.DropdownList(box, dropdown.Options.Count, dropdown.MaxVisibleOptions, GameView);
                var first = GuiRuntime!.DropdownFirstRow;
                var choice = Enumerable.Range(first, visible).FirstOrDefault(i => i + 1 != dropdown.SelectedIndex, -1);
                if (choice >= 0)
                {
                    Step = $"choose {dropdown.Options[choice]}";
                    PickedWeather = dropdown.Options[choice];
                    foreach (var wait in ClickAt(list.X + list.Width * 0.5f, list.Y + (choice - first + 0.5f) * row))
                    {
                        yield return wait;
                    }

                    foreach (var wait in Seconds(0.5))
                    {
                        yield return wait;
                    }

                    WeatherShown = dropdown.Selected;
                }
            }

            foreach (var wait in Shot(shots, "5-pause-after"))
            {
                yield return wait;
            }

            Step = "P: drive on";
            Press(Keys.P);
            foreach (var wait in Seconds(1.5))
            {
                yield return wait;
            }

            Resumed = Playing && Named("DamageSwitch") is null;
            foreach (var wait in Shot(shots, "6-driving-again"))
            {
                yield return wait;
            }

            Close();
        }
    }
}
