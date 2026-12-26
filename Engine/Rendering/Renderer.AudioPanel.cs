using Wisko.Engine.Audio;
using Wisko.Engine.Editor;
using Wisko.Engine.Input;
using Wisko.Engine.UI;
using Wisko.Engine.World;

namespace Wisko.Engine.Rendering;

// The Audio panel: ToolBench ▸ Audio. The project's sounds (import, preview) and the selected
// objects' sound settings; every change is one undo step (Edit Mode only), like the Physics panel.
public sealed partial class Renderer
{
    private const string AudioPlayMessage = "Stop Play Mode to change sounds.";

    private readonly AudioPanel _audioPanel = new();
    private bool _audioPanelOn;
    private int _chosenSound = -1;
    private int _soundScroll;
    private int _previewVoice;
    private string _audioStatus = string.Empty;
    private IReadOnlyList<string> _projectSounds = [];
    private string? _projectSoundsRoot;
    private double _projectSoundsRead = double.NegativeInfinity;

    // A slider drag: which one, the Parts it changes and their state when it started (one undo step on release).
    private string? _audioDrag;
    private Part[]? _audioDragParts;
    private PartSnapshot[]? _audioDragBefore;

    /// <summary>Asks for a sound file (WAV, OGG, MP3) and imports it into the project (returns its project path, or null).</summary>
    internal Func<string?>? SoundRequested { get; set; }

    internal bool AudioPanelVisible => _audioPanelOn && _workspace is not null;

    internal IReadOnlyList<string> AudioPanelSounds => _projectSounds;

    private UiBox AudioPanelRect
    {
        get
        {
            var left = (PhysicsPanelVisible ? PhysicsPanelRect.Width : 0f) + (AnimationPanelVisible ? AnimationPanelRect.Width : 0f);
            return new UiBox(left, ToolbarRenderer.ToolbarHeight, MathF.Min(AudioPanel.Width, MathF.Max(0f, _width - RightPanelWidth - left)),
                MathF.Max(0f, _height - ToolbarRenderer.ToolbarHeight));
        }
    }

    private bool IsOverAudioPanel(float x, float y) => AudioPanelVisible && AudioPanelRect.Contains(x, y);

    internal void OpenAudioPanel()
    {
        _audioPanelOn = true;
        RefreshProjectSounds(force: true);
        Console.WriteLine("[Audio] Panel open");
    }

    private void CloseAudioPanel()
    {
        _audioPanelOn = false;
        StopPreview();
        Console.WriteLine("[Audio] Panel closed");
    }

    // The sounds list follows the project folder (read at most once a second; at once after an import).
    private void RefreshProjectSounds(bool force)
    {
        if (!force && ProjectRoot == _projectSoundsRoot && _editorClock - _projectSoundsRead < 1d)
        {
            return;
        }

        var chosen = _chosenSound >= 0 && _chosenSound < _projectSounds.Count ? _projectSounds[_chosenSound] : null;
        _projectSounds = AudioEngine.ProjectSounds(ProjectRoot);
        _projectSoundsRoot = ProjectRoot;
        _projectSoundsRead = _editorClock;
        _chosenSound = chosen is null ? (_projectSounds.Count > 0 ? 0 : -1) : IndexOfSound(chosen);
        _soundScroll = global::System.Math.Clamp(_soundScroll, 0, global::System.Math.Max(0, _projectSounds.Count - AudioPanel.VisibleSounds));
    }

    private int IndexOfSound(string path)
    {
        for (var i = 0; i < _projectSounds.Count; i++)
        {
            if (string.Equals(_projectSounds[i], path, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return _projectSounds.Count > 0 ? 0 : -1;
    }

    private void HandleAudioPanel(InputManager input)
    {
        if (!AudioPanelVisible)
        {
            return;
        }

        RefreshProjectSounds(force: false);
        var panel = AudioPanelRect;
        if (_audioDrag is { } dragging)
        {
            _toolbarConsumedClick = true;
            if (input.IsLeftMouseHeld)
            {
                ApplyAudioSlider(dragging, input.MouseX, panel);
            }
            else
            {
                CommitAudioDrag();
            }

            return;
        }

        if (!panel.Contains(input.MouseX, input.MouseY))
        {
            return;
        }

        if (input.ScrollDelta != 0f && AudioPanel.ListArea(panel).Contains(input.MouseX, input.MouseY))
        {
            _soundScroll = global::System.Math.Clamp(_soundScroll - global::System.Math.Sign(input.ScrollDelta), 0,
                global::System.Math.Max(0, _projectSounds.Count - AudioPanel.VisibleSounds));
            _wheelConsumed = true;
        }
        else if (input.ScrollDelta != 0f)
        {
            _wheelConsumed = true;
        }

        if (_toolbarConsumedClick || !input.LeftMousePressed)
        {
            return;
        }

        _toolbarConsumedClick = true;
        var (x, y) = (input.MouseX, input.MouseY);
        if (AudioPanel.CloseButton(panel).Contains(x, y))
        {
            CloseAudioPanel();
            return;
        }

        for (var i = 0; i < AudioPanel.VisibleSounds; i++)
        {
            var index = _soundScroll + i;
            if (index >= _projectSounds.Count)
            {
                break;
            }

            if (AudioPanel.PreviewButton(panel, i).Contains(x, y))
            {
                _chosenSound = index;
                Preview(_projectSounds[index], null);
                return;
            }

            if (AudioPanel.SoundRow(panel, i).Contains(x, y))
            {
                _chosenSound = index;
                return;
            }
        }

        if (AudioPanel.ImportButton(panel).Contains(x, y))
        {
            ImportSound();
        }
        else if (AudioPanel.StopPreviewButton(panel).Contains(x, y))
        {
            StopPreview();
        }
        else if (SelectedPartsArray() is not { Length: > 0 } parts)
        {
        }
        else if (AudioPanel.AssignButton(panel).Contains(x, y) && _chosenSound >= 0 && _chosenSound < _projectSounds.Count)
        {
            var clip = _projectSounds[_chosenSound];
            ChangeSound("Sound", parts, part => part.Sound = (part.Sound ?? new PartSound()) with { Clip = clip }, $"Sound {Path.GetFileName(clip)}");
        }
        else if (AudioPanel.RemoveButton(panel).Contains(x, y))
        {
            ChangeSound("Remove Sound", parts, part => part.Sound = null, "Sound removed");
        }
        else if (parts.All(part => part.Sound is not null))
        {
            if (AudioPanel.VolumeTrack(panel).Contains(x, y))
            {
                BeginAudioDrag("volume", parts, x, panel);
            }
            else if (AudioPanel.PitchTrack(panel).Contains(x, y))
            {
                BeginAudioDrag("pitch", parts, x, panel);
            }
            else if (AudioPanel.RangeTrack(panel).Contains(x, y))
            {
                BeginAudioDrag("range", parts, x, panel);
            }
            else if (AudioPanel.LoopRow(panel).Contains(x, y))
            {
                var on = !parts.All(part => part.Sound!.Loop);
                ChangeSound("Sound Loop", parts, part => part.Sound = part.Sound! with { Loop = on }, $"Loop {(on ? "on" : "off")}");
            }
            else if (AudioPanel.PlayOnStartRow(panel).Contains(x, y))
            {
                var on = !parts.All(part => part.Sound!.PlayOnStart);
                ChangeSound("Sound Play on Start", parts, part => part.Sound = part.Sound! with { PlayOnStart = on }, $"Play on Start {(on ? "on" : "off")}");
            }
            else if (AudioPanel.SpatialRow(panel).Contains(x, y))
            {
                var on = !parts.All(part => part.Sound!.Spatial);
                ChangeSound("Sound 3D", parts, part => part.Sound = part.Sound! with { Spatial = on }, $"3D {(on ? "on" : "off")}");
            }
            else if (AudioPanel.BusChoice(panel).Contains(x, y))
            {
                var choice = AudioPanel.BusChoice(panel);
                var buses = PartSound.BusChoices;
                var current = global::System.Math.Max(0, buses.ToList().IndexOf(parts[0].Sound!.Bus));
                var next = buses[(current + (x < choice.X + choice.Width * 0.5f ? -1 : 1) + buses.Count) % buses.Count];
                ChangeSound("Sound Bus", parts, part => part.Sound = part.Sound! with { Bus = next }, $"Bus {next}");
            }
        }
    }

    // One sound change for these Parts: applied, then one undo step (none when nothing changed). Edit Mode only.
    private void ChangeSound(string label, Part[] parts, Action<Part> apply, string description)
    {
        if (_playMode.IsPlaying)
        {
            _toast.Show(AudioPlayMessage);
            return;
        }

        var before = parts.Select(PartSnapshot.FromPart).ToArray();
        foreach (var part in parts)
        {
            apply(part);
            part.Sound = part.Sound?.Sanitized();
        }

        RecordSoundChange(label, parts, before, description);
    }

    private void RecordSoundChange(string label, Part[] parts, PartSnapshot[] before, string description)
    {
        var after = parts.Select(PartSnapshot.FromPart).ToArray();
        if (before.Zip(after).All(pair => Equals(pair.First.Sound, pair.Second.Sound)))
        {
            return;
        }

        _editorHistory.Push(EditorCommand.GraphicsChange(label, parts, before, after));
        _audioStatus = description;
        Console.WriteLine($"[Audio] {description}: {(parts.Length == 1 ? parts[0].Name : $"{parts.Length} parts")}");
    }

    private void BeginAudioDrag(string key, Part[] parts, float x, UiBox panel)
    {
        if (_playMode.IsPlaying)
        {
            _toast.Show(AudioPlayMessage);
            return;
        }

        _audioDrag = key;
        _audioDragParts = parts;
        _audioDragBefore = parts.Select(PartSnapshot.FromPart).ToArray();
        ApplyAudioSlider(key, x, panel);
    }

    private void ApplyAudioSlider(string key, float x, UiBox panel)
    {
        if (_audioDragParts is not { } parts)
        {
            return;
        }

        foreach (var part in parts)
        {
            if (part.Sound is not { } sound)
            {
                continue;
            }

            part.Sound = key switch
            {
                "volume" => sound with { Volume = AudioPanel.VolumeFrom(AudioPanel.FractionAt(AudioPanel.VolumeTrack(panel), x)) },
                "pitch" => sound with { Pitch = AudioPanel.PitchFrom(AudioPanel.FractionAt(AudioPanel.PitchTrack(panel), x)) },
                _ => sound with { MaxDistance = AudioPanel.RangeFrom(AudioPanel.FractionAt(AudioPanel.RangeTrack(panel), x)) }
            };
            part.Sound = part.Sound.Sanitized();
        }
    }

    private void CommitAudioDrag()
    {
        if (_audioDragParts is { } parts && _audioDragBefore is { } before && _audioDrag is { } key)
        {
            var label = key switch { "volume" => "Sound Volume", "pitch" => "Sound Pitch", _ => "Sound Range" };
            RecordSoundChange(label, parts, before, label);
        }

        _audioDrag = null;
        _audioDragParts = null;
        _audioDragBefore = null;
    }

    private void ImportSound()
    {
        if (_playMode.IsPlaying)
        {
            _toast.Show(AudioPlayMessage);
            return;
        }

        if (SoundRequested?.Invoke() is not { } imported)
        {
            return;
        }

        RefreshProjectSounds(force: true);
        _chosenSound = IndexOfSound(imported);
        _soundScroll = global::System.Math.Clamp(_chosenSound - AudioPanel.VisibleSounds + 1, 0, global::System.Math.Max(0, _projectSounds.Count - AudioPanel.VisibleSounds));
        _audioStatus = $"Imported {Path.GetFileName(imported)}";
    }

    // A sound heard as it is (on the UI bus, flat), or a Part's sound with its volume and pitch.
    internal bool Preview(string clipPath, PartSound? settings)
    {
        StopPreview();
        if (!Audio.TryGetClip(ProjectRoot, clipPath, out var clip, out var error))
        {
            _audioStatus = error ?? "The sound could not play";
            _toast.Show($"Sound not played: {_audioStatus}", 4f);
            return false;
        }

        _previewVoice = Audio.Mixer.Play(clip!, new AudioPlayOptions
        {
            Bus = AudioMixer.UiBus,
            Volume = settings?.Volume ?? 1f,
            Pitch = settings?.Pitch ?? 1f
        });
        _audioStatus = $"Playing {Path.GetFileName(clipPath)} ({clip!.Seconds:0.0} s)";
        Console.WriteLine($"[Audio] Preview {clipPath}");
        return true;
    }

    internal bool PreviewPlaying => _previewVoice != 0 && _audioEngine?.Mixer.IsPlaying(_previewVoice) == true;

    private void StopPreview()
    {
        if (_previewVoice != 0)
        {
            _audioEngine?.Mixer.Stop(_previewVoice, 0.05f);
            _previewVoice = 0;
        }
    }

    private void RenderAudioPanel(float dpiScale)
    {
        if (!AudioPanelVisible)
        {
            return;
        }

        var selected = _selection?.SelectedParts ?? [];
        var first = selected.Count > 0 ? selected[0] : null;
        var sound = first?.Sound;
        var same = sound is not null && selected.All(part => Equals(part.Sound?.Clip, sound.Clip));
        var view = new AudioPanelView(
            _projectSounds,
            _chosenSound,
            _soundScroll,
            PreviewPlaying,
            selected.Count switch { 0 => "Select an object to give it a sound", 1 => first!.Name, _ => $"{selected.Count} objects" },
            selected.Count > 0,
            sound is null ? null : same ? sound.Clip : "Mixed",
            sound?.Volume ?? 1f,
            sound?.Pitch ?? 1f,
            sound?.MaxDistance ?? 200f,
            StateOf(selected, part => part.Sound?.Loop == true),
            StateOf(selected, part => part.Sound?.PlayOnStart == true),
            StateOf(selected, part => part.Sound?.Spatial == true),
            sound?.Bus ?? "Effects",
            !_playMode.IsPlaying,
            _audioStatus);
        _audioPanel.Render(AudioPanelRect, view, _lastMouseX, _lastMouseY, _width, _height, dpiScale);
    }
}
