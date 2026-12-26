using Wisko.Engine.Audio;

namespace Wisko.Engine.Rendering;

// The editor's sound: one AudioEngine for the application, made on first use (Play, a preview).
// The listener is the 3D view's camera (the game camera while playing).
public sealed partial class Renderer
{
    private AudioEngine? _audioEngine;

    /// <summary>Tests: use a silent output instead of the sound device.</summary>
    internal static bool SilentAudioForTests { get; set; }

    /// <summary>Sound is suspended (silent, every sound holding where it is) or not; does not open the sound device.</summary>
    internal void SuspendAudio(bool suspended)
    {
        if (_audioEngine is not null)
        {
            _audioEngine.Mixer.Suspended = suspended;
        }
    }

    /// <summary>The application's audio (made on first use).</summary>
    internal AudioEngine Audio
    {
        get
        {
            if (_audioEngine is null)
            {
                _audioEngine = SilentAudioForTests ? new AudioEngine(new NullAudioOutput()) : AudioEngine.CreateDefault();
                _playMode.AudioEngine = _audioEngine;
            }

            return _audioEngine;
        }
    }

    // Each frame: the listener follows the view's camera.
    private void UpdateAudioListener()
    {
        _audioEngine?.SetListener(_camera.Position, _camera.Forward, _camera.Up);
    }

    // A new project (or the Hub): the old project's sounds stop and its clips are forgotten.
    private void ResetProjectAudio() => _audioEngine?.ResetProject();

    private void ShutdownAudio()
    {
        _audioEngine?.Dispose();
        _audioEngine = null;
    }
}
