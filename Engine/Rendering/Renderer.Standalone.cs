using Wisko.Engine.Input;
using Wisko.Engine.Scripting;

namespace Wisko.Engine.Rendering;

// The renderer inside an exported game (Engine/Runtime/GameApplication). The same world, Play session,
// GUI, physics, audio and scripts as the editor's Immersive Play, without any editor part: no toolbar, panels, tabs,
// gizmos, selection outlines, light or collider overlays, code editor or GUI editor are created, updated or drawn.
//
// Input ownership in an exported game:
// - Every key reaches the game, Escape included. Escape first lets go of a focused game TextBox (the game does not see
//   that Escape), as in the editor; it never ends the game. Closing the window (its button, Alt+F4) ends it.
// - F3 (statistics) only in a Development build; F11 / Alt+Enter (fullscreen) are the GameApplication's, when allowed.
// - Script errors go to the player's log; a Development build also shows them as messages on screen.
// - A runtime failure the editor would answer by stopping Play ends the session with StandaloneFault set: the
//   GameApplication shows it on an error screen instead of the world.
public sealed partial class Renderer
{
    private bool _standalone;
    private bool _standaloneDevelopment;
    private bool _gameQuitRequested;
    private EditorGameHost? _editorGameHost;

    /// <summary>Running inside an exported game (set by <see cref="ConfigureStandalone"/> before <see cref="Initialize"/>).</summary>
    internal bool Standalone => _standalone;

    /// <summary>Why the exported game's session ended on its own (a runtime failure); null while it runs.</summary>
    internal string? StandaloneFault { get; private set; }

    /// <summary>The editor: the name and version scripts read through Game (export settings, else the project's name).</summary>
    internal string GameName { get; set; } = string.Empty;

    /// <inheritdoc cref="GameName"/>
    internal string GameVersion { get; set; } = string.Empty;

    /// <summary>
    /// Makes this renderer an exported game's: call once, before <see cref="Initialize"/>. A Development build keeps the
    /// statistics overlay (F3) and shows script errors on screen.
    /// </summary>
    internal void ConfigureStandalone(bool developmentBuild, IScriptGameHost gameHost, string savesFolder)
    {
        _standalone = true;
        _standaloneDevelopment = developmentBuild;
        _playMode.GameHost = gameHost;
        _playMode.SavesFolder = savesFolder;
    }

    /// <summary>Starts the game's Play session (the exported game's only one). False with the reason when it cannot start.</summary>
    internal bool TryStartStandalonePlay(InputManager input, bool mouseLocked, out string? error)
    {
        error = null;
        if (!_standalone || _workspace is null || _selection is null || _playMode.IsPlaying)
        {
            error = "the game's scene is not loaded";
            return false;
        }

        _immersivePlay = true;
        _playCamera ??= new PlayCamera(_camera, () => (_width, _height), locked => CursorLockChanged?.Invoke(locked), visible => CursorVisibilityChanged?.Invoke(visible));
        _playCamera.Begin();
        _playMode.CameraHost = _playCamera;
        _playMode.AtmosphereSource = _atmosphere.Settings;
        _playMode.GraphicsSource = _graphicsState.Settings;
        _playMode.CameraFeedsSupported = SupportsCameraFeeds;
        _ = Audio; // the sound device opens with the session
        if (!_playMode.TryStart(ProjectRoot, _workspace, _selection.SelectedParts, input.ScriptInput, out var startError))
        {
            _playCamera.End();
            _immersivePlay = false;
            error = startError;
            return false;
        }

        _playMode.Gui!.ButtonClicked += OnGuiButtonClicked;
        ApplyPlayMembershipChanges();
        _playStartedThisFrame = true;
        _pendingScriptMessages.Clear();
        _scriptToastCooldown = 0f;
        _scriptToastsShown = 0;
        CollectScriptMessages();
        if (mouseLocked)
        {
            // The game starts holding the mouse, as if its first script had called Input.SetMouseLocked(true).
            _playCamera.MouseLocked = true;
        }

        Console.WriteLine($"[Game] Started ({_playMode.Runtime?.Scripts.Count ?? 0} script(s))");
        return true;
    }

    /// <summary>One exported-game frame: the game's own input (its GUI, text boxes, clicks, the view camera), then the scripts.</summary>
    internal void UpdateStandalone(InputManager input, float deltaTime)
    {
        _toolbarConsumedClick = false;
        _wheelConsumed = false;
        _physicsKeyboardThisFrame = false;
        _guiKeyboardThisFrame = false;
        _editorClock += deltaTime;
        UpdateAudioListener();
        _lastMouseX = input.MouseX;
        _lastMouseY = input.MouseY;
        _runtimeTextBoxKeyboard = false;
        if (_standaloneDevelopment && input.StatisticsTogglePressed)
        {
            ToggleStatisticsOverlay();
        }

        if (StandaloneFault is not null || !_playMode.IsPlaying)
        {
            _toast.Update(deltaTime);
            return;
        }

        // Escape lets go of a focused game TextBox first; the game does not see that Escape (as in the editor).
        if (input.EscapePressed && _playMode.Gui?.ReleaseFocus(submitted: false, byEscape: true) == true)
        {
            Console.WriteLine("[GUI] Escape: the text box let go of the keyboard");
            _runtimeTextBoxKeyboard = true;
        }
        else
        {
            HandleRuntimeTextBox(input);
        }

        if (GameHoldsMouse)
        {
            UpdatePlayMode(input, deltaTime, suppressScriptInput: false);
        }
        else
        {
            HandleCamera(input, deltaTime);
            HandleRuntimeGuiInput(input);
            if (_workspace is not null)
            {
                HandlePlayViewportClick(input, MouseRay.FromScreen(input.MouseX, input.MouseY, _width, _height, _camera));
            }

            UpdatePlayMode(input, deltaTime, suppressScriptInput: false);
        }

        _toast.Update(deltaTime);
    }

    /// <summary>Ends the exported game's session (shutdown): scripts, physics, audio and GUI are released.</summary>
    internal void EndStandalonePlay()
    {
        if (_standalone && _playMode.IsPlaying && _workspace is not null)
        {
            _playMode.Stop(_workspace);
            _playCamera?.End();
        }

        _immersivePlay = false;
    }

    // The exported game's screen: the game GUI over the whole window; a Development build adds statistics and messages.
    private void RenderStandaloneScreenUi(float dpiScale)
    {
        RenderRuntimeGui(dpiScale);
        if (_standaloneDevelopment)
        {
            _statistics.Render(_width, _height, dpiScale, 0f, 0f);
            _toast.Render(_width, _height, dpiScale);
        }
    }

    // A runtime failure: the editor stops Play; an exported game ends its session and shows why.
    private void FailStandalone(string message)
    {
        StandaloneFault = message;
        Console.WriteLine($"[Game] The game stopped: {message}");
        EndStandalonePlay();
    }

    // Exported game, Release build: script problems go to the log only (they are already there).
    private bool StandaloneHidesScriptMessages => _standalone && !_standaloneDevelopment;

    // The editor's Play: what Game reads, and Game.Quit leaving Play (after the frame that asked).
    private IScriptGameHost EditorGameHostFor() => _editorGameHost ??= new EditorGameHost(this);

    // Game.Quit() in the editor: Play ends at the start of the next frame, with a message.
    private void HandleEditorGameQuit()
    {
        if (!_gameQuitRequested)
        {
            return;
        }

        _gameQuitRequested = false;
        if (_playMode.IsPlaying && !_standalone)
        {
            StopPlay(showToast: false);
            _toast.Show("The game called Game.Quit() — Play stopped");
        }
    }

    private sealed class EditorGameHost(Renderer renderer) : IScriptGameHost
    {
        public string Name => renderer.GameName;

        public string Version => renderer.GameVersion;

        public bool IsExported => false;

        public bool Fullscreen
        {
            get => renderer._fullscreenNow;
            set
            {
                // Only Immersive Play can fill the screen; Debug Play keeps the editor's window.
                if (renderer.ImmersivePlaying)
                {
                    renderer.SetFullscreenPlay(value, remember: false);
                }
            }
        }

        public void RequestQuit() => renderer._gameQuitRequested = true;
    }
}
