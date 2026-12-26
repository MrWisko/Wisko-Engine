using Wisko.Engine.Math;

namespace Wisko.Engine.Audio;

/// <summary>
/// The application's sound: one <see cref="AudioMixer"/>, its output device, and the project's clips
/// (WAV files in the project, decoded once and kept while used, up to <see cref="MaxCacheBytes"/>).
/// Windows plays through waveOut; macOS output is prepared but off until validated (WISKO_AUDIO_MACOS=on); without a
/// device everything works silently (headless, tests).
/// </summary>
public sealed class AudioEngine : IDisposable
{
    /// <summary>Decoded clips kept in memory (least recently used ones go first).</summary>
    public const long MaxCacheBytes = 512L * 1024 * 1024;

    private readonly Dictionary<string, CachedClip> _clips = new(StringComparer.OrdinalIgnoreCase);
    private long _clock;

    public AudioEngine(IAudioOutput output)
    {
        Mixer = new AudioMixer();
        Output = output;
        Output.Start(Mixer);
    }

    public AudioMixer Mixer { get; }

    public IAudioOutput Output { get; }

    public long CachedBytes => _clips.Values.Sum(c => c.Clip.Bytes);

    public int CachedClips => _clips.Count;

    /// <summary>The platform's device, or a silent output (logged) when there is none.</summary>
    public static AudioEngine CreateDefault()
    {
        if (OperatingSystem.IsWindows())
        {
            var winmm = new WinMmAudioOutput();
            if (winmm.TryOpen(out var error))
            {
                Console.WriteLine($"[Audio] Output: {winmm.Name}, {AudioMixer.SampleRate} Hz stereo, {winmm.LatencySeconds * 1000:0} ms queued");
                return new AudioEngine(winmm);
            }

            winmm.Dispose();
            Console.WriteLine($"[Audio] No sound output ({error}); sounds play silently");
            return new AudioEngine(new NullAudioOutput());
        }

        if (OperatingSystem.IsMacOS() && string.Equals(Environment.GetEnvironmentVariable("WISKO_AUDIO_MACOS"), "on", StringComparison.OrdinalIgnoreCase))
        {
            var queue = new MacAudioQueueOutput();
            if (queue.TryOpen(out var error))
            {
                Console.WriteLine($"[Audio] Output: {queue.Name} (validation pending), {AudioMixer.SampleRate} Hz stereo");
                return new AudioEngine(queue);
            }

            queue.Dispose();
            Console.WriteLine($"[Audio] No sound output ({error}); sounds play silently");
            return new AudioEngine(new NullAudioOutput());
        }

        Console.WriteLine("[Audio] Sound output is not available on this platform yet (macOS: pending validation); sounds play silently");
        return new AudioEngine(new NullAudioOutput());
    }

    /// <summary>The folder of a project where imported sounds go.</summary>
    public const string SoundsFolder = "Assets/Sounds";

    /// <summary>
    /// A project's sound by its project path ("Assets/Sounds/door.wav"): decoded on first use, then from memory (until
    /// the file changes). Refused: paths outside the project, other formats, files that do not decode.
    /// </summary>
    public bool TryGetClip(string? projectRoot, string relativePath, out AudioClip? clip, out string? error)
    {
        clip = null;
        if (projectRoot is null)
        {
            error = "sounds come from a saved project (this world has no folder yet)";
            return false;
        }

        if (!TryResolve(projectRoot, relativePath, out var full, out error))
        {
            return false;
        }

        if (!File.Exists(full))
        {
            error = $"no sound file \"{relativePath}\" in the project";
            return false;
        }

        var stamp = File.GetLastWriteTimeUtc(full);
        if (_clips.TryGetValue(full, out var cached) && cached.Stamp == stamp)
        {
            cached.LastUsed = ++_clock;
            clip = cached.Clip;
            return true;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"\"{relativePath}\": could not read the file ({ex.Message})";
            return false;
        }

        // Named by its project path (Sound.Path); the format follows the extension (WAV, OGG Vorbis, MP3).
        if (!AudioClip.TryDecode(relativePath, Path.GetExtension(full), bytes, out clip, out var decodeError))
        {
            error = $"\"{relativePath}\": {decodeError}";
            return false;
        }

        _clips[full] = new CachedClip(clip!, stamp) { LastUsed = ++_clock };
        Evict();
        return true;
    }

    /// <summary>A safe project path for a sound: relative, forward slashes, inside the project, ".wav", ".ogg" or ".mp3".</summary>
    public static bool TryResolve(string projectRoot, string relativePath, out string fullPath, out string? error)
    {
        fullPath = string.Empty;
        error = null;
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Length > 260 || relativePath.Contains("..", StringComparison.Ordinal)
            || Path.IsPathRooted(relativePath) || relativePath.Contains(':') || relativePath.Any(char.IsControl))
        {
            error = $"\"{relativePath}\" is not a project path (e.g. \"Assets/Sounds/door.wav\")";
            return false;
        }

        if (!AudioClip.IsSupportedFile(relativePath))
        {
            error = $"\"{relativePath}\": Wisko plays {AudioClip.SupportedFormatsText} files (.wav, .ogg, .mp3)";
            return false;
        }

        var root = Path.GetFullPath(projectRoot);
        fullPath = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullPath.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            error = $"\"{relativePath}\" is outside the project";
            return false;
        }

        return true;
    }

    /// <summary>The project's sounds (WAV, OGG and MP3 files under Assets/Sounds), as project paths, sorted.</summary>
    public static IReadOnlyList<string> ProjectSounds(string? projectRoot)
    {
        if (projectRoot is null)
        {
            return [];
        }

        var folder = Path.Combine(projectRoot, "Assets", "Sounds");
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
            .Where(AudioClip.IsSupportedFile)
            .Select(f => Path.GetRelativePath(projectRoot, f).Replace('\\', '/'))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Copies a sound file (WAV, OGG Vorbis or MP3) into the project's Assets/Sounds after checking it decodes: a free
    /// name when one is taken ("Name 2"); nothing is ever overwritten, and the copy appears complete or not at all.
    /// Returns its project path.
    /// </summary>
    public static bool TryImport(string sourceFile, string projectRoot, out string? projectPath, out string? error)
    {
        projectPath = null;
        if (!AudioClip.IsSupportedFile(sourceFile))
        {
            error = $"Wisko imports {AudioClip.SupportedFormatsText} sounds (.wav, .ogg, .mp3)";
            return false;
        }

        if (!AudioClip.TryLoad(sourceFile, out _, out error))
        {
            return false;
        }

        var folder = Path.Combine(projectRoot, "Assets", "Sounds");
        Directory.CreateDirectory(folder);
        var name = Path.GetFileNameWithoutExtension(sourceFile);
        var extension = Path.GetExtension(sourceFile).ToLowerInvariant();
        var bytes = File.ReadAllBytes(sourceFile);
        var target = Path.Combine(folder, name + extension);
        for (var n = 2; File.Exists(target); n++)
        {
            target = Path.Combine(folder, $"{name} {n}{extension}");
        }

        Platform.AtomicFile.WriteNew(target, stream => stream.Write(bytes));
        projectPath = Path.GetRelativePath(projectRoot, target).Replace('\\', '/');
        return true;
    }

    /// <summary>The listener follows a camera: position, forward and up.</summary>
    public void SetListener(Vector3 position, Vector3 forward, Vector3 up) => Mixer.SetListener(position, forward, up);

    /// <summary>A new project: its clips are forgotten and every sound stops.</summary>
    public void ResetProject()
    {
        Mixer.StopAll();
        Mixer.ResetBuses();
        _clips.Clear();
    }

    private void Evict()
    {
        while (CachedBytes > MaxCacheBytes && _clips.Count > 1)
        {
            var oldest = _clips.MinBy(pair => pair.Value.LastUsed);
            _clips.Remove(oldest.Key);
        }
    }

    public void Dispose()
    {
        Mixer.StopAll();
        Output.Dispose();
    }

    private sealed class CachedClip(AudioClip clip, DateTime stamp)
    {
        public AudioClip Clip { get; } = clip;

        public DateTime Stamp { get; } = stamp;

        public long LastUsed { get; set; }
    }
}
