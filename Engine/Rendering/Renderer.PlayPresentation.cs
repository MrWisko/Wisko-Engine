using Wisko.Engine.Input;
using Wisko.Engine.UI;

namespace Wisko.Engine.Rendering;

/// <summary>How Play shows the game.</summary>
public enum PlayPresentation
{
    /// <summary>The game alone in the window: no toolbar, panels, tabs, Output or editor overlays. Esc returns.</summary>
    Immersive,

    /// <summary>Debug Play: the game inside the editor, every panel visible (the behaviour before 1.0.0).</summary>
    Debug
}

// Immersive Play: Play shows the game alone in the window; Debug Play keeps the editor around it.
//
// Input ownership while playing:
// - Esc always belongs to the editor: it first leaves a game text box, then returns to the editor (stops Play).
// - F3 (statistics overlay) works in both; the game still receives the key.
// - F5 starts or stops Play (Immersive); Shift+F5 starts Debug Play; F11 switches fullscreen
//   while playing (the game receives F5 and F11 too).
// - Immersive: every other key and click belongs to the game (no editor shortcuts, selection or panels).
// - Debug Play: the editor's panels keep the mouse over them, as before 1.0.0.
public sealed partial class Renderer
{
    private bool _immersivePlay;
    private bool _fullscreenPlay;
    private bool _fullscreenNow;

    /// <summary>Tests: the presentation every Play uses (null: the editor's own choice). Older GUI flows use Debug.</summary>
    internal static PlayPresentation? PresentationForTests { get; set; }

    /// <summary>Asks the window for fullscreen (true) or its previous state (false).</summary>
    internal Action<bool>? FullscreenRequested { get; set; }

    /// <summary>Playing with the editor hidden.</summary>
    internal bool ImmersivePlaying => _playMode.IsPlaying && _immersivePlay;

    internal bool FullscreenPlay => _fullscreenPlay;

    internal bool FullscreenNow => _fullscreenNow;

    // The Play button and F5: Immersive; with Shift: Debug Play.
    private static PlayPresentation PresentationFor(bool debug) =>
        PresentationForTests ?? (debug ? PlayPresentation.Debug : PlayPresentation.Immersive);

    // F5 / Shift+F5 / F11, in every editor state but a modal question.
    private void HandlePlayKeys(InputManager input)
    {
        if (_confirm.IsOpen)
        {
            return;
        }

        if (input.PlayKeyPressed)
        {
            if (_playMode.IsPlaying)
            {
                StopPlay(showToast: true);
            }
            else
            {
                StartPlayAs(input, PresentationFor(debug: input.ShiftHeld));
            }
        }
        else if (input.FullscreenKeyPressed && _playMode.IsPlaying)
        {
            SetFullscreenPlay(!_fullscreenNow, remember: false);
        }
    }

    internal void StartPlayAs(InputManager input, PlayPresentation presentation)
    {
        _immersivePlay = presentation == PlayPresentation.Immersive;
        StartPlay(input);
        if (!_playMode.IsPlaying)
        {
            _immersivePlay = false;
            return;
        }

        ActivateTab(DocumentTabHit.SceneView);
        _toolbar.CloseMenu();
        if (_immersivePlay)
        {
            _toast.Show(_fullscreenPlay ? "Playing — Esc to return to the editor · F11 window" : "Playing — Esc to return to the editor · F11 fullscreen", 3f);
            if (_fullscreenPlay)
            {
                SetFullscreenPlay(true, remember: false);
            }
        }

        Console.WriteLine($"[Play] {(_immersivePlay ? "Immersive" : "Debug")} Play{(_fullscreenNow ? ", fullscreen" : string.Empty)}");
    }

    // Leaving Play: back to the editor's window state.
    private void EndPlayPresentation()
    {
        _immersivePlay = false;
        if (_fullscreenNow)
        {
            SetFullscreenPlay(false, remember: false);
        }
    }

    private void SetFullscreenPlay(bool on, bool remember)
    {
        if (remember)
        {
            _fullscreenPlay = on;
        }

        if (_fullscreenNow != on && (_playMode.IsPlaying || !on))
        {
            _fullscreenNow = on;
            FullscreenRequested?.Invoke(on);
        }
    }

    internal void ToggleFullscreenPlayPreference()
    {
        SetFullscreenPlay(!_fullscreenPlay, remember: true);
        _toast.Show(_fullscreenPlay ? "Immersive Play goes fullscreen" : "Immersive Play stays in the window");
    }

    // Immersive Play's frame: the game's own input only (its GUI, its text boxes, clicks on its objects, the view
    // camera when no script holds it), then the scripts.
    private void UpdateImmersivePlay(InputManager input, float deltaTime)
    {
        HandleRuntimeTextBox(input);
        HandleCamera(input, deltaTime);
        HandleRuntimeGuiInput(input);
        if (!_toolbarConsumedClick && _workspace is not null)
        {
            HandlePlayViewportClick(input, MouseRay.FromScreen(input.MouseX, input.MouseY, _width, _height, _camera));
        }

        UpdatePlayMode(input, deltaTime, suppressScriptInput: false);
        _toast.Update(deltaTime);
    }

    // Immersive Play's screen: the game GUI over the whole window, the statistics overlay, a question, a message.
    private void RenderImmersiveScreenUi(float dpiScale)
    {
        RenderRuntimeGui(dpiScale);
        _statistics.Render(_width, _height, dpiScale, 0f, 0f);
        _confirm.Render(_width, _height, dpiScale);
        _toast.Render(_width, _height, dpiScale);
    }
}
