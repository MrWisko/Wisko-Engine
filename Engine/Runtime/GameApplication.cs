using System.Diagnostics;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Common.Input;
using OpenTK.Windowing.GraphicsLibraryFramework;
using StbImageSharp;
using Wisko.Engine.Assets;
using Wisko.Engine.Atmosphere;
using Wisko.Engine.Core;
using Wisko.Engine.Graphics;
using Wisko.Engine.Gui;
using Wisko.Engine.Input;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Backend;
using Wisko.Engine.Scripting;
using Wisko.Engine.World;

namespace Wisko.Engine.Runtime;

/// <summary>Everything an exported game needs to start: its folders, its description and the player's data folders.</summary>
public sealed class GameLaunch
{
    /// <summary>The folder holding the game's executable.</summary>
    public required string GameFolder { get; init; }

    /// <summary>The game's Content folder (wisko-game.json, the project files, icon and splash).</summary>
    public required string ContentFolder { get; init; }

    public required GameManifest Manifest { get; init; }

    public required PlayerDataPaths PlayerData { get; init; }

    /// <summary>The player's log file (named on the error screen), or null.</summary>
    public string? LogPath { get; init; }

    /// <summary>Testing: the game closes itself this many seconds after it started playing (null: never).</summary>
    public double? QuitAfterSeconds { get; init; }

    /// <summary>Testing and measurement: a JSON file written at exit with startup times and frame statistics (null: none).</summary>
    public string? MeasurementPath { get; init; }

    /// <summary>The game's project folder inside Content.</summary>
    public string ProjectFolder => Path.Combine(ContentFolder, Manifest.ProjectFolder);
}

/// <summary>
/// An exported game: one window running the game's one Play session with the engine's real systems
/// (rendering, physics, audio, Lua, animation, GUI, assets), without any part of the editor. It starts with an optional
/// splash picture and a loading screen while the project loads on a background thread, then plays until the window
/// closes or a script calls Game.Quit(). A failure while loading or playing ends on an error screen that names the log.
/// See docs/game-export-v1/WISKO-STANDALONE-RUNTIME-ARCHITECTURE.md.
/// </summary>
public sealed class GameApplication : IWindowApplication, IScriptGameHost, IDisposable
{
    private readonly GameLaunch _launch;
    private readonly GameManifest _manifest;
    private readonly InputManager _input = new();
    private readonly Workspace _workspace = new();
    private readonly EditorSelection _selection = new();
    private readonly ModelAssetCache _models = new();
    private readonly Renderer _renderer;
    private readonly EngineWindow _window;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private PlayerDisplaySettings _display;
    private Phase _phase = Phase.Loading;
    private Task<LoadedGame>? _loading;
    private string? _failure;
    private bool _quitRequested;
    private bool _fullscreen;
    private bool _paused;
    private bool _firstFrameLogged;
    private GameScreens? _screens;
    private bool _disposed;
    private double _firstFrameMs = -1;
    private double _playingMs = -1;
    private double _playingSeconds;
    private long _playingFrames;
    private readonly FrameMeasurement _measurement = new();

    private enum Phase
    {
        Loading,
        Playing,
        Failed
    }

    private sealed record LoadedGame(SceneContents Scene, AtmosphereSettings Atmosphere, GraphicsSettings Graphics, GuiDocument Gui, int UnavailableModels);

    public GameApplication(GameLaunch launch)
    {
        _launch = launch;
        _manifest = launch.Manifest;
        var defaults = _manifest.Display;
        if (defaults.RememberPlayerSettings)
        {
            _display = PlayerDisplaySettings.Load(launch.PlayerData.Settings, defaults, out var note);
            Console.WriteLine($"[Game] Player display settings: {note}");
        }
        else
        {
            _display = PlayerDisplaySettings.From(defaults);
        }

        var title = string.IsNullOrWhiteSpace(_manifest.Startup.WindowTitle) ? _manifest.Name : _manifest.Startup.WindowTitle;
        var settings = new EngineApplicationSettings
        {
            Title = title,
            Width = _display.Width,
            Height = _display.Height,
            Icon = LoadIcon(),
            ProjectsRootPath = launch.ContentFolder,
            RenderBackend = RenderBackendKind.OpenGL,
            Resizable = defaults.Resizable,
            VSync = defaults.VSync,
            FrameRateLimit = defaults.FrameRateLimit
        };

        _renderer = new Renderer(settings.Width, settings.Height, RenderBackendKind.OpenGL)
        {
            EditorGraphics = EditorGraphicsPreferences.Default with { ViewportQuality = QualityOf(defaults.Quality), PlayFullscreen = FullscreenKind.Borderless }
        };
        _renderer.ConfigureStandalone(_manifest.Configuration == GameBuildConfiguration.Development, this, launch.PlayerData.Saves);
        _window = EngineWindow.Create(settings, _input, _renderer, this);
        _renderer.CursorLockChanged = locked => _window.SetGameCursorLocked(locked);
        _renderer.CursorVisibilityChanged = visible => _window.GameCursorHidden = !(visible ?? _manifest.Startup.CursorVisible);
        _renderer.FullscreenRequested = on => _window.SetPlayFullscreen(on, _renderer.EditorGraphics);
        _window.GameCursorHidden = !_manifest.Startup.CursorVisible;
    }

    /// <summary>Runs the game until its window closes.</summary>
    public void Run() => _window.Run();

    /// <summary>Why the game stopped on its error screen (null: it did not).</summary>
    public string? Failure => _failure;

    // ------------------------------------------------------------------------------------------------ IScriptGameHost

    string IScriptGameHost.Name => _manifest.Name;

    string IScriptGameHost.Version => _manifest.Version;

    bool IScriptGameHost.IsExported => true;

    bool IScriptGameHost.Fullscreen
    {
        get => _fullscreen;
        set => SetFullscreen(value);
    }

    void IScriptGameHost.RequestQuit() => _quitRequested = true;

    // ------------------------------------------------------------------------------------------------ IWindowApplication

    // Escape belongs to the game: only closing the window ends it.
    bool IWindowApplication.InterceptsEscape => false;

    bool IWindowApplication.TryConsumeEscape() => true;

    bool IWindowApplication.ShouldBeginRightMouseLook(float mouseX, float mouseY) =>
        _phase == Phase.Playing && !_paused && _renderer.ShouldBeginRightMouseLook(mouseX, mouseY);

    bool IWindowApplication.RequestClose()
    {
        Console.WriteLine("[Game] The window is closing");
        return true;
    }

    void IWindowApplication.Initialize()
    {
        _renderer.PrepareBackend();
        var scene = new SceneComposer();
        DefaultEnvironment.Build(scene);
        _renderer.Initialize(scene, _workspace, _selection);
        _renderer.SetClipboard(new WindowClipboard(_window));
        _screens = new GameScreens(_renderer.UiBackend, _manifest, _launch);
        if (_display.WindowMode != GameWindowMode.Windowed)
        {
            SetFullscreen(true, _display.WindowMode);
        }

        // The project loads on a background thread (CPU only); the window keeps drawing the loading screen meanwhile.
        var project = _launch.ProjectFolder;
        _loading = Task.Run(() => LoadProject(project));
        Console.WriteLine($"[Game] Loading \"{_manifest.Name}\" {_manifest.Version} ({_manifest.Configuration})");
    }

    void IWindowApplication.Update(float deltaTime)
    {
        Time.DeltaTime = deltaTime;
        Time.TotalTime += deltaTime;
        _input.BeginFrame(_window);
        try
        {
            if (_manifest.Display.AllowFullscreenToggle && (_input.FullscreenKeyPressed || AltEnterPressed()))
            {
                SetFullscreen(!_fullscreen);
            }

            switch (_phase)
            {
                case Phase.Loading:
                    UpdateLoading();
                    break;
                case Phase.Playing:
                    UpdatePlaying(deltaTime);
                    break;
            }
        }
        catch (Exception ex)
        {
            Fail($"an unexpected error ({ex.GetType().Name}: {ex.Message})", ex);
        }

        _input.EndFrame();
        if (_quitRequested)
        {
            _quitRequested = false;
            Console.WriteLine("[Game] Quitting");
            _window.Close();
        }
    }

    void IWindowApplication.Render()
    {
        try
        {
            if (_phase == Phase.Playing && !Minimized)
            {
                _renderer.Render();
            }
            else if (_screens is { } screens)
            {
                _renderer.BeginScreenUiFrame();
                var elapsed = _clock.Elapsed.TotalSeconds;
                if (_phase == Phase.Failed)
                {
                    screens.DrawError(_renderer.LogicalWidth, _renderer.LogicalHeight, _renderer.UiDpiScale, _failure ?? "unknown error");
                }
                else
                {
                    screens.DrawLoading(_renderer.LogicalWidth, _renderer.LogicalHeight, _renderer.UiDpiScale, elapsed);
                }
            }
        }
        catch (Exception ex) when (_phase != Phase.Failed)
        {
            Fail($"drawing failed ({ex.GetType().Name}: {ex.Message})", ex);
        }

        if (!_firstFrameLogged)
        {
            _firstFrameLogged = true;
            _firstFrameMs = SinceProcessStart();
            Console.WriteLine(FormattableString.Invariant($"[Startup] First frame {_firstFrameMs:F0} ms after the process started"));
        }
    }

    void IWindowApplication.Shutdown()
    {
        Console.WriteLine("[Game] Shutting down");
        SaveDisplaySettings();
        WriteMeasurement();
        try
        {
            _renderer.EndStandalonePlay();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Game] The game session did not end cleanly: {ex.Message}");
        }

        _screens?.Dispose();
        _screens = null;
        _renderer.Shutdown();
        _models.Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.Dispose();
    }

    // ------------------------------------------------------------------------------------------------ frames

    private bool Minimized => _window.WindowState == WindowState.Minimized || _window.ClientSize.X <= 0 || _window.ClientSize.Y <= 0;

    private void UpdateLoading()
    {
        if (_loading is not { IsCompleted: true } loading)
        {
            return;
        }

        // The splash picture stays at least its time on screen (loading went on meanwhile).
        if (_screens is { HasSplash: true } && _clock.Elapsed.TotalSeconds < _manifest.Startup.SplashSeconds)
        {
            return;
        }

        if (loading.IsFaulted || loading.IsCanceled)
        {
            var error = loading.Exception?.GetBaseException();
            Fail(error is GameLoadException known ? known.Message : $"the game could not be loaded ({error?.Message ?? "cancelled"})", error);
            return;
        }

        var game = loading.Result;
        var project = _launch.ProjectFolder;
        var watch = Stopwatch.StartNew();
        _renderer.LoadGui(game.Gui);
        _renderer.ProjectRoot = project;
        _renderer.LoadAtmosphere(game.Atmosphere);
        _renderer.ProjectId = _manifest.GameId;
        _renderer.LoadGraphics(game.Graphics);
        _renderer.ReplaceWorkspace(game.Scene.Parts, resetCamera: true, game.Scene.RemovedEnvironment);
        _renderer.LoadSharedAssets(project);
        Console.WriteLine(FormattableString.Invariant(
            $"[Game] Scene ready: {game.Scene.Parts.Count} objects, {game.Gui.Count} GUI elements, GPU upload {watch.Elapsed.TotalMilliseconds:F0} ms"));
        if (game.UnavailableModels > 0)
        {
            Console.WriteLine($"[Game] {game.UnavailableModels} model(s) could not be loaded (they show as placeholder boxes)");
        }

        if (!_renderer.TryStartStandalonePlay(_input, _manifest.Startup.CursorCaptured, out var startError))
        {
            Fail($"the game could not start ({startError})", null);
            return;
        }

        _phase = Phase.Playing;
        _screens?.ReleaseSplash();
        _playingMs = SinceProcessStart();
        Console.WriteLine(FormattableString.Invariant($"[Startup] Playing {_playingMs:F0} ms after the process started"));
    }

    private void UpdatePlaying(float deltaTime)
    {
        if (Minimized)
        {
            // Nothing to show: no frame, and a short rest instead of spinning (vsync does not pace a minimized window).
            Thread.Sleep(16);
            return;
        }

        var pause = _manifest.Startup.PauseWhenUnfocused && !_window.IsFocused;
        if (pause != _paused)
        {
            _paused = pause;
            _renderer.SuspendAudio(pause);
            Console.WriteLine(pause ? "[Game] Paused: the window is in the background" : "[Game] Resumed");
        }

        if (_paused)
        {
            return;
        }

        _renderer.UpdateStandalone(_input, deltaTime);
        if (_renderer.StandaloneFault is { } fault)
        {
            Fail(fault, null);
        }

        // The first frames' times include starting the game (the scene upload and Play's start): not gameplay frames.
        _playingFrames++;
        if (_playingFrames <= 2)
        {
            return;
        }

        _playingSeconds += deltaTime;
        if (deltaTime > 0.25f)
        {
            Console.WriteLine(FormattableString.Invariant($"[Game] A long frame: {deltaTime * 1000f:F0} ms, {_playingSeconds:F1} s into the game"));
        }

        if (_launch.MeasurementPath is not null)
        {
            // The first second after starting settles (shaders, first uploads); then every frame counts.
            if (_playingSeconds > 1.0)
            {
                _measurement.AddFrame(deltaTime * 1000.0, _renderer.Universal?.GpuBytes);
            }
        }

        if (_launch.QuitAfterSeconds is { } quitAfter && _playingSeconds >= quitAfter)
        {
            Console.WriteLine(FormattableString.Invariant($"[Game] Quitting after {quitAfter:0.#} s (--quit-after)"));
            _quitRequested = true;
        }
    }

    private void Fail(string message, Exception? exception)
    {
        if (_phase == Phase.Failed)
        {
            return;
        }

        _phase = Phase.Failed;
        _failure = message;
        Console.WriteLine($"[Game] Error: {message}");
        if (exception is not null)
        {
            Console.WriteLine(exception.ToString());
        }

        try
        {
            _renderer.EndStandalonePlay();
            _renderer.SuspendAudio(true);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Game] The game session did not end cleanly: {ex.Message}");
        }

        _window.SetGameCursorLocked(false);
        _window.GameCursorHidden = false;
    }

    private bool AltEnterPressed() =>
        _input.EnterPressed && (_window.KeyboardState.IsKeyDown(Keys.LeftAlt) || _window.KeyboardState.IsKeyDown(Keys.RightAlt));

    // Fullscreen as <paramref name="mode"/> (Borderless or Fullscreen), else the game's own fullscreen kind: exclusive when
    // the game starts exclusive, borderless otherwise. The player's choice is remembered (when the game remembers it).
    private void SetFullscreen(bool on, GameWindowMode? mode = null)
    {
        if (on == _fullscreen)
        {
            return;
        }

        var target = on
            ? mode is GameWindowMode.Borderless or GameWindowMode.Fullscreen ? mode.Value
                : _manifest.Display.WindowMode == GameWindowMode.Fullscreen ? GameWindowMode.Fullscreen : GameWindowMode.Borderless
            : GameWindowMode.Windowed;
        var kind = target == GameWindowMode.Fullscreen ? FullscreenKind.Exclusive : FullscreenKind.Borderless;
        _renderer.EditorGraphics = _renderer.EditorGraphics with { PlayFullscreen = kind };
        _window.SetPlayFullscreen(on, _renderer.EditorGraphics);
        _fullscreen = on;
        _display = _display with { WindowMode = target };
        Console.WriteLine($"[Game] {target}");
    }

    private void SaveDisplaySettings()
    {
        if (!_manifest.Display.RememberPlayerSettings)
        {
            return;
        }

        // The windowed size is the one to remember (a fullscreen window has the monitor's size).
        var size = _window.ClientSize;
        var settings = _fullscreen || size.X < GameDisplayOptions.MinSize || size.Y < GameDisplayOptions.MinSize
            ? _display
            : _display with { Width = size.X, Height = size.Y };
        if (!settings.TrySave(_launch.PlayerData.Settings, out var error))
        {
            Console.WriteLine($"[Game] Could not save the display settings: {error}");
        }
    }

    // ------------------------------------------------------------------------------------------------ loading

    // Background thread: CPU work only (no GPU, no renderer). Never writes into the game's folder.
    private LoadedGame LoadProject(string project)
    {
        var watch = Stopwatch.StartNew();
        var scenePath = Path.Combine(project, _manifest.Startup.StartupScene);
        if (!File.Exists(scenePath))
        {
            throw new GameLoadException($"the game's scene ({_manifest.Startup.StartupScene}) is missing; reinstall the game");
        }

        _models.SetProject(project);
        _models.CookedFolder = Path.Combine(project, CookedModelFile.FolderName);
        var unavailable = 0;
        ModelAsset? ResolveModel(string assetPath)
        {
            var asset = _models.Load(assetPath, out _);
            if (asset is null)
            {
                unavailable++;
            }

            return asset;
        }

        if (!SceneFile.TryLoadScene(scenePath, ResolveModel, out var scene, out var sceneError))
        {
            throw new GameLoadException($"the game's scene could not be read ({sceneError})");
        }

        var atmosphere = AtmosphereFile.Load(Path.Combine(project, AtmosphereFile.FileName), out var atmosphereStatus, out var atmosphereProblem);
        if (atmosphereStatus == AtmosphereLoadStatus.Invalid)
        {
            Console.WriteLine($"[Atmosphere] Could not read the game's atmosphere ({atmosphereProblem}); using the defaults");
        }

        var graphics = GraphicsFile.Load(Path.Combine(project, GraphicsFile.FileName), out var graphicsStatus, out var graphicsProblem);
        if (graphicsStatus == GraphicsLoadStatus.Invalid)
        {
            Console.WriteLine($"[Graphics] Could not read the game's graphics settings ({graphicsProblem}); using the Classic renderer");
        }

        var gui = GuiFile.Load(Path.Combine(project, GuiFile.FileName), out _, readOnly: true);
        Console.WriteLine(FormattableString.Invariant($"[Game] Project read in {watch.Elapsed.TotalMilliseconds:F0} ms ({_models.Count} model(s))"));
        return new LoadedGame(scene, atmosphere, graphics, gui, unavailable);
    }

    private WindowIcon? LoadIcon()
    {
        if (_manifest.Icon is not { } icon)
        {
            return null;
        }

        try
        {
            var decoded = ImageResult.FromMemory(File.ReadAllBytes(Path.Combine(_launch.ContentFolder, icon)), ColorComponents.RedGreenBlueAlpha);
            return new WindowIcon(new OpenTK.Windowing.Common.Input.Image(decoded.Width, decoded.Height, decoded.Data));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Game] The window icon could not be read: {ex.Message}");
            return null;
        }
    }

    // --measure: startup times, frame-time percentiles and peak memory, as JSON (unmeasured values are null, never 0).
    private void WriteMeasurement()
    {
        if (_launch.MeasurementPath is not { } path)
        {
            return;
        }

        try
        {
            using var process = Process.GetCurrentProcess();
            var result = new Dictionary<string, object?>
            {
                ["game"] = _manifest.Name,
                ["configuration"] = _manifest.Configuration.ToString(),
                ["firstFrameMs"] = _firstFrameMs >= 0 ? global::System.Math.Round(_firstFrameMs) : null,
                ["playingMs"] = _playingMs >= 0 ? global::System.Math.Round(_playingMs) : null,
                ["playedSeconds"] = global::System.Math.Round(_playingSeconds, 2)
            };
            foreach (var (key, value) in _measurement.Results())
            {
                result[key] = value;
            }

            result["peakWorkingSetMb"] = global::System.Math.Round(process.PeakWorkingSet64 / 1048576.0, 1);
            result["privateMb"] = global::System.Math.Round(process.PrivateMemorySize64 / 1048576.0, 1);
            result["failure"] = _failure;
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(result, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Game] Could not write the measurement: {ex.Message}");
        }
    }

    private static ViewportQuality QualityOf(GameQuality quality) => quality switch
    {
        GameQuality.Low => ViewportQuality.Low,
        GameQuality.Medium => ViewportQuality.Medium,
        GameQuality.High => ViewportQuality.High,
        GameQuality.Ultra => ViewportQuality.Ultra,
        _ => ViewportQuality.Project
    };

    private static double SinceProcessStart() => (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
}

/// <summary>A problem loading an exported game, worded for its player.</summary>
public sealed class GameLoadException(string message) : Exception(message);
