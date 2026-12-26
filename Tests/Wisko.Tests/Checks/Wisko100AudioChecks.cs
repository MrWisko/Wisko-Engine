using System.Diagnostics;
using System.Globalization;
using Wisko.Engine.Audio;
using Wisko.Engine.Editor;
using Wisko.Engine.Math;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Wisko 1.0.0, M1 audio: WAV decoding (formats, channels, resampling, refusals), the mixer measured sample by sample
/// (levels, buses, pitch, loops, fades, pause, spatial attenuation and panning, voice limit, limiter, effects), project
/// sound files (paths, import, cache), Lua (Audio, Sound, object.Sound, Part sounds in Play), Scene.json, and the real
/// Windows device driven silently (master volume 0).
/// </summary>
internal static class Wisko100AudioChecks
{
    private const int Rate = AudioMixer.SampleRate;

    // A WAV file's bytes: PCM 8/16/24/32-bit or float (format 3), interleaved channels.
    internal static byte[] Wav(float[] samples, int channels, int rate, int bits, bool isFloat = false)
    {
        var bytesPerSample = bits / 8;
        var dataLength = samples.Length * bytesPerSample;
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8);
        w.Write(36 + dataLength);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)(isFloat ? 3 : 1));
        w.Write((short)channels);
        w.Write(rate);
        w.Write(rate * channels * bytesPerSample);
        w.Write((short)(channels * bytesPerSample));
        w.Write((short)bits);
        w.Write("data"u8);
        w.Write(dataLength);
        foreach (var s in samples)
        {
            var v = global::System.Math.Clamp(s, -1f, 1f);
            switch (bits)
            {
                case 8:
                    w.Write((byte)global::System.Math.Clamp((int)MathF.Round(v * 127f + 128f), 0, 255));
                    break;
                case 16:
                    w.Write((short)MathF.Round(v * 32767f));
                    break;
                case 24:
                    var i24 = (int)MathF.Round(v * 8388607f);
                    w.Write((byte)(i24 & 0xFF));
                    w.Write((byte)((i24 >> 8) & 0xFF));
                    w.Write((byte)((i24 >> 16) & 0xFF));
                    break;
                default:
                    if (isFloat)
                    {
                        w.Write(v);
                    }
                    else
                    {
                        w.Write((int)global::System.Math.Round(v * 2147483647d));
                    }

                    break;
            }
        }

        w.Flush();
        return stream.ToArray();
    }

    internal static float[] Sine(float hz, double seconds, int rate, float amplitude = 0.5f, int channels = 1)
    {
        var frames = (int)(seconds * rate);
        var s = new float[frames * channels];
        for (var f = 0; f < frames; f++)
        {
            var v = amplitude * MathF.Sin(2f * MathF.PI * hz * f / rate);
            for (var c = 0; c < channels; c++)
            {
                s[f * channels + c] = v;
            }
        }

        return s;
    }

    private static double Rms(ReadOnlySpan<float> s, int channel, int from = 0)
    {
        double sum = 0;
        var n = 0;
        for (var i = from * 2 + channel; i < s.Length; i += 2)
        {
            sum += s[i] * s[i];
            n++;
        }

        return n == 0 ? 0 : global::System.Math.Sqrt(sum / n);
    }

    private static float[] Render(AudioMixer mixer, int frames)
    {
        var buffer = new float[frames * 2];
        for (var at = 0; at < frames; at += 512)
        {
            var n = global::System.Math.Min(512, frames - at);
            mixer.Render(buffer.AsSpan(at * 2, n * 2), n);
        }

        return buffer;
    }

    private static AudioClip Constant(float value, double seconds) =>
        AudioClip.FromSamples("dc", Enumerable.Repeat(value, (int)(seconds * Rate)).ToArray(), 1, Rate);

    public static void Decoding(TestReport report)
    {
        var sine = Sine(440f, 0.1, 48000);
        foreach (var (bits, isFloat) in new[] { (8, false), (16, false), (24, false), (32, false), (32, true) })
        {
            var ok = AudioClip.TryDecodeWav("t", Wav(sine, 1, 48000, bits, isFloat), out var clip, out var error);
            var maxError = ok ? sine.Select((v, i) => MathF.Abs(v - clip!.Samples[i])).Max() : 1f;
            var tolerance = bits == 8 ? 0.01f : 1e-4f;
            report.Check($"M1 WAV: {(isFloat ? "float" : "PCM")} {bits}-bit mono decodes to the same samples (±{tolerance})",
                ok && clip!.Channels == 1 && clip.Frames == sine.Length && maxError <= tolerance, error ?? $"max error {maxError}");
        }

        var stereo = new float[2000];
        for (var f = 0; f < 1000; f++)
        {
            stereo[f * 2] = 0.25f;
            stereo[f * 2 + 1] = -0.5f;
        }

        AudioClip.TryDecodeWav("s", Wav(stereo, 2, 48000, 16), out var st, out _);
        report.Check("M1 WAV: stereo keeps left and right apart", st is { Channels: 2 } && MathF.Abs(st.Samples[0] - 0.25f) < 1e-3f && MathF.Abs(st.Samples[1] + 0.5f) < 1e-3f);

        var quad = new float[400];
        for (var f = 0; f < 100; f++)
        {
            quad[f * 4] = 0.2f;
            quad[f * 4 + 1] = 0.4f;
            quad[f * 4 + 2] = 0.2f;
            quad[f * 4 + 3] = 0.4f;
        }

        AudioClip.TryDecodeWav("q", Wav(quad, 4, 48000, 16), out var q, out _);
        report.Check("M1 WAV: four channels fold into stereo (even left, odd right, averaged)", q is { Channels: 2 } && MathF.Abs(q.Samples[0] - 0.2f) < 1e-3f && MathF.Abs(q.Samples[1] - 0.4f) < 1e-3f);

        var cd = Sine(1000f, 1.0, 44100);
        AudioClip.TryDecodeWav("cd", Wav(cd, 1, 44100, 16), out var resampled, out _);
        var zeroCrossings = 0;
        for (var i = 1; i < resampled!.Frames; i++)
        {
            zeroCrossings += resampled.Samples[i - 1] < 0f && resampled.Samples[i] >= 0f ? 1 : 0;
        }

        report.Check("M1 WAV: 44.1 kHz is resampled to 48 kHz (1 s stays 1 s, a 1 kHz tone stays 1 kHz)",
            MathF.Abs(resampled.Frames - 48000) <= 1 && global::System.Math.Abs(zeroCrossings - 1000) <= 2, $"{resampled.Frames} frames, {zeroCrossings} cycles");

        report.Check("M1 WAV: a file that is not WAV is refused with a reason", !AudioClip.TryDecodeWav("x", "OggS0000000000"u8, out _, out var notWav) && notWav!.Contains("not a WAV", StringComparison.Ordinal));
        var adpcm = Wav(sine, 1, 48000, 16);
        adpcm[20] = 2; // MS ADPCM
        report.Check("M1 WAV: compressed WAV (ADPCM) is refused, naming what works", !AudioClip.TryDecodeWav("x", adpcm, out _, out var adpcmError) && adpcmError!.Contains("PCM", StringComparison.Ordinal), adpcmError);
        report.Check("M1 WAV: empty sound data is refused", !AudioClip.TryDecodeWav("x", Wav([], 1, 48000, 16), out _, out _));
    }

    public static void Mixing(TestReport report)
    {
        // Levels: a flat sound in the middle plays as recorded; two add up; buses scale; mute silences.
        var mixer = new AudioMixer();
        mixer.Play(Constant(0.2f, 1), new AudioPlayOptions());
        var one = Render(mixer, 4800);
        report.Check("M1 mixer: a flat sound in the middle plays at its recorded level on both sides",
            MathF.Abs(one[100] - 0.2f) < 1e-4f && MathF.Abs(one[101] - 0.2f) < 1e-4f, $"{one[100]} {one[101]}");
        mixer.Play(Constant(0.1f, 1), new AudioPlayOptions { Bus = AudioMixer.MusicBus });
        var two = Render(mixer, 480);
        report.Check("M1 mixer: two sounds add up", MathF.Abs(two[10] - 0.3f) < 1e-4f, $"{two[10]}");
        mixer.SetBusVolume(AudioMixer.MusicBus, 0.5f);
        var halfMusic = Render(mixer, 480);
        report.Check("M1 mixer: a bus's volume scales only its sounds (Music at 0.5)", MathF.Abs(halfMusic[10] - 0.25f) < 1e-4f, $"{halfMusic[10]}");
        mixer.SetBusMuted(AudioMixer.EffectsBus, true);
        var muted = Render(mixer, 480);
        report.Check("M1 mixer: muting a bus silences its sounds", MathF.Abs(muted[10] - 0.05f) < 1e-4f, $"{muted[10]}");
        mixer.SetBusVolume(AudioMixer.MasterBus, 0f);
        report.Check("M1 mixer: Master at 0 silences everything", Render(mixer, 480).All(v => v == 0f));

        // Pitch: a 1 s sound at pitch 2 ends after 0.5 s; looping keeps it going.
        mixer = new AudioMixer();
        var fast = mixer.Play(Constant(0.1f, 1), new AudioPlayOptions { Pitch = 2f });
        Render(mixer, 23000);
        var stillAt23k = mixer.Exists(fast);
        Render(mixer, 1500);
        report.Check("M1 mixer: pitch 2 plays a 1 s sound in 0.5 s", stillAt23k && !mixer.Exists(fast));
        var looped = mixer.Play(Constant(0.1f, 0.1), new AudioPlayOptions { Loop = true });
        Render(mixer, 48000);
        report.Check("M1 mixer: a looping sound keeps playing past its end", mixer.IsPlaying(looped) && mixer.TimeOf(looped) < 0.1);
        mixer.Stop(looped, 0.1f);
        Render(mixer, 4000);
        var fading = mixer.Exists(looped);
        Render(mixer, 1000);
        report.Check("M1 mixer: Stop with a fade ends after the fade (0.1 s)", fading && !mixer.Exists(looped));

        // Fade in; pause and resume.
        mixer = new AudioMixer();
        var fadeIn = mixer.Play(Constant(0.4f, 2), new AudioPlayOptions { FadeIn = 0.5f });
        var start = Render(mixer, 48000);
        report.Check("M1 mixer: FadeIn rises from silence to full over its time",
            MathF.Abs(start[0]) < 0.001f && MathF.Abs(start[12000 * 2] - 0.2f) < 0.01f && MathF.Abs(start[30000 * 2] - 0.4f) < 1e-4f,
            $"{start[0]} {start[12000 * 2]} {start[30000 * 2]}");
        mixer.SetPaused(fadeIn, true);
        var t = mixer.TimeOf(fadeIn);
        var paused = Render(mixer, 4800);
        mixer.SetPaused(fadeIn, false);
        Render(mixer, 480);
        report.Check("M1 mixer: a paused sound is silent and keeps its place, then resumes",
            paused.All(v => v == 0f) && MathF.Abs((float)(mixer.TimeOf(fadeIn) - t - 0.01)) < 1e-3f);

        // In the world: distance, panning, silence past MaxDistance.
        mixer = new AudioMixer();
        mixer.SetListener(Vector3.Zero, new Vector3(0f, 0f, -1f), new Vector3(0f, 1f, 0f));
        var right = mixer.Play(Constant(0.5f, 1), new AudioPlayOptions { Position = new Vector3(5f, 0f, 0f), MinDistance = 10f });
        var r = Render(mixer, 480);
        report.Check("M1 spatial: a sound to the listener's right is louder on the right", r[201] > r[200] * 3f, $"L {r[200]:0.000} R {r[201]:0.000}");
        mixer.Update(right, o => o with { Position = new Vector3(0f, 0f, -20f) });
        var ahead = Render(mixer, 480);
        report.Check("M1 spatial: twice MinDistance away, straight ahead: half level, centred",
            MathF.Abs(ahead[200] - 0.25f) < 0.01f && MathF.Abs(ahead[200] - ahead[201]) < 1e-4f, $"{ahead[200]} {ahead[201]}");
        mixer.Update(right, o => o with { Position = new Vector3(0f, 0f, -500f) });
        report.Check("M1 spatial: beyond MaxDistance (200) it is silent", Render(mixer, 480).All(v => v == 0f));
        mixer.SetListener(new Vector3(0f, 0f, -499f), new Vector3(0f, 0f, -1f), new Vector3(0f, 1f, 0f));
        report.Check("M1 spatial: the listener moving next to it makes it heard again at full level",
            MathF.Abs(Render(mixer, 480)[200] - 0.5f) < 0.01f);

        // Voice limit and the limiter.
        mixer = new AudioMixer();
        for (var i = 0; i < 70; i++)
        {
            mixer.Play(Constant(0.3f, 1), new AudioPlayOptions());
        }

        var loud = Render(mixer, 480);
        report.Check($"M1 mixer: at most {AudioMixer.MaxVoices} voices (6 made room) and the limiter keeps the output within ±1",
            mixer.VoiceCount == AudioMixer.MaxVoices && mixer.VoicesStolen == 6 && loud.All(v => MathF.Abs(v) <= 1f), $"{mixer.VoiceCount} voices, max {loud.Max()}");

        // Threads: the device thread renders while the game plays and stops sounds.
        mixer = new AudioMixer();
        var clip = Constant(0.1f, 0.05);
        Exception? failure = null;
        var stop = false;
        var thread = new Thread(() =>
        {
            var block = new float[1024];
            try
            {
                while (!Volatile.Read(ref stop))
                {
                    mixer.Render(block, 512);
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.Start();
        var watch = Stopwatch.StartNew();
        var ids = new List<int>();
        while (watch.ElapsedMilliseconds < 300)
        {
            ids.Add(mixer.Play(clip, new AudioPlayOptions { Pitch = 0.5f + ids.Count % 5 * 0.3f }));
            if (ids.Count % 3 == 0)
            {
                mixer.Stop(ids[^2]);
                mixer.Update(ids[^1], o => o with { Volume = 0.5f });
            }
        }

        Volatile.Write(ref stop, true);
        thread.Join();
        report.Check("M1 mixer: rendering on a device thread while the game plays, changes and stops sounds (300 ms) never fails",
            failure is null, failure?.Message ?? $"{ids.Count} plays");
    }

    public static void Effects(TestReport report)
    {
        static double Through(IAudioEffect effect, float hz)
        {
            var s = Sine(hz, 0.5, Rate, 0.5f, 2);
            effect.Process(s, s.Length / 2);
            return Rms(s, 0, Rate / 10) / (0.5 / global::System.Math.Sqrt(2));
        }

        var low = Through(new FilterEffect(false, 500f), 100f);
        var lowCut = Through(new FilterEffect(false, 500f), 5000f);
        report.Check("M1 effects: LowPass at 500 Hz passes 100 Hz (>0.95) and cuts 5 kHz (<0.02)", low > 0.95 && lowCut < 0.02,
            string.Create(CultureInfo.InvariantCulture, $"{low:0.000} / {lowCut:0.0000}"));
        var high = Through(new FilterEffect(true, 2000f), 8000f);
        var highCut = Through(new FilterEffect(true, 2000f), 100f);
        report.Check("M1 effects: HighPass at 2 kHz passes 8 kHz and cuts 100 Hz", high > 0.95 && highCut < 0.01,
            string.Create(CultureInfo.InvariantCulture, $"{high:0.000} / {highCut:0.0000}"));

        var echo = new EchoEffect { Delay = 0.1f, Feedback = 0.5f, Mix = 0.5f };
        var impulse = new float[Rate * 2];
        impulse[0] = impulse[1] = 1f;
        echo.Process(impulse, Rate);
        var at = Rate / 10;
        report.Check("M1 effects: Echo repeats an impulse after Delay (0.1 s) at Mix, then again fed back",
            MathF.Abs(impulse[at * 2] - 0.5f) < 1e-4f && MathF.Abs(impulse[at * 4] - 0.25f) < 1e-4f && MathF.Abs(impulse[at * 2 - 2]) < 1e-6f,
            $"{impulse[at * 2]} {impulse[at * 4]}");

        var reverb = new ReverbEffect { Room = 0.8f, Mix = 0.5f };
        var clap = new float[Rate * 2];
        for (var i = 0; i < 100; i++)
        {
            clap[i * 2] = clap[i * 2 + 1] = 0.8f;
        }

        reverb.Process(clap, Rate);
        var tail = Rms(clap, 0, Rate / 5);
        report.Check("M1 effects: Reverb leaves a tail after a short sound (energy 0.2 s later), and it fades", tail > 0.001 && Rms(clap, 0, Rate * 9 / 10) < tail,
            string.Create(CultureInfo.InvariantCulture, $"tail RMS {tail:0.0000}"));

        // On a bus, through the mixer.
        var mixer = new AudioMixer();
        mixer.SetBusEffect(AudioMixer.EffectsBus, "LowPass", new FilterEffect(false, 300f));
        var bright = AudioClip.FromSamples("hi", Sine(6000f, 0.5, Rate), 1, Rate);
        mixer.Play(bright, new AudioPlayOptions());
        var filtered = Render(mixer, Rate / 4);
        mixer.SetBusEffect(AudioMixer.EffectsBus, "LowPass", null);
        mixer.Play(bright, new AudioPlayOptions());
        report.Check("M1 effects: a bus effect applies to its sounds, and removing it restores them",
            Rms(filtered, 0, 2400) < 0.01 && mixer.BusEffects(AudioMixer.EffectsBus).Count == 0);
    }

    public static void ProjectFiles(TestReport report, string dir)
    {
        Directory.CreateDirectory(dir);
        var root = Path.Combine(dir, "Proj");
        Directory.CreateDirectory(root);
        var outside = AudioEngine.TryResolve(root, "../secret.wav", out _, out var e1);
        var absolute = AudioEngine.TryResolve(root, "C:/x.wav", out _, out _);
        var flac = AudioEngine.TryResolve(root, "Assets/Sounds/music.flac", out _, out var e3);
        report.Check("M1 files: paths outside the project, absolute paths and other formats (FLAC) are refused with a reason",
            !outside && e1 is not null && !absolute && !flac && e3 is not null && e3.Contains("WAV, OGG (Vorbis) and MP3", StringComparison.Ordinal), e3);
        var compressed = AudioEngine.TryResolve(root, "Assets/Sounds/music.ogg", out _, out var oggError)
            && AudioEngine.TryResolve(root, "Assets/Sounds/voice.MP3", out _, out _);
        report.Check("M1 files: OGG and MP3 project paths are accepted (owner-approved decoders)", compressed, oggError);

        var source = Path.Combine(dir, "door.wav");
        File.WriteAllBytes(source, Wav(Sine(300f, 0.2, 22050), 1, 22050, 16));
        var imported = AudioEngine.TryImport(source, root, out var path1, out var importError);
        AudioEngine.TryImport(source, root, out var path2, out _);
        report.Check("M1 files: Import copies a WAV into Assets/Sounds (a second copy gets a free name)",
            imported && path1 == "Assets/Sounds/door.wav" && path2 == "Assets/Sounds/door 2.wav" && File.Exists(Path.Combine(root, "Assets", "Sounds", "door.wav")),
            importError ?? $"{path1}, {path2}");
        File.WriteAllText(Path.Combine(dir, "fake.wav"), "not a sound");
        report.Check("M1 files: a file that does not decode is not imported", !AudioEngine.TryImport(Path.Combine(dir, "fake.wav"), root, out _, out _));
        report.Check("M1 files: the project's sounds are listed", AudioEngine.ProjectSounds(root).SequenceEqual(["Assets/Sounds/door 2.wav", "Assets/Sounds/door.wav"]));

        using var engine = new AudioEngine(new NullAudioOutput());
        engine.TryGetClip(root, "Assets/Sounds/door.wav", out var a, out _);
        engine.TryGetClip(root, "Assets/Sounds/door.wav", out var b, out _);
        report.Check("M1 files: a sound decodes once and is reused (resampled to 48 kHz, named by its project path)",
            a is not null && ReferenceEquals(a, b) && a.Name == "Assets/Sounds/door.wav" && MathF.Abs((float)a.Seconds - 0.2f) < 0.001f);
        File.WriteAllBytes(Path.Combine(root, "Assets", "Sounds", "door.wav"), Wav(Sine(300f, 0.4, 22050), 1, 22050, 16));
        File.SetLastWriteTimeUtc(Path.Combine(root, "Assets", "Sounds", "door.wav"), DateTime.UtcNow.AddSeconds(5));
        engine.TryGetClip(root, "Assets/Sounds/door.wav", out var c, out _);
        report.Check("M1 files: a changed file is read again", c is not null && !ReferenceEquals(a, c) && MathF.Abs((float)c.Seconds - 0.4f) < 0.001f);
        report.Check("M1 files: a missing sound is named", !engine.TryGetClip(root, "Assets/Sounds/none.wav", out _, out var missing) && missing!.Contains("none.wav", StringComparison.Ordinal));

        // OGG and MP3: imported with their own extension, listed, decoded through the engine's cache.
        var oggSource = Path.Combine(dir, "wind.ogg");
        File.WriteAllBytes(oggSource, AudioFixtures.SilentOgg(345, 2, 44100));
        var mp3Source = Path.Combine(dir, "voice.mp3");
        File.WriteAllBytes(mp3Source, AudioFixtures.SilentMp3(40, stereo: false));
        var importedOgg = AudioEngine.TryImport(oggSource, root, out var oggPath, out var oggImportError);
        var importedMp3 = AudioEngine.TryImport(mp3Source, root, out var mp3Path, out var mp3ImportError);
        report.Check("M1 files: Import copies OGG and MP3 files with their own extension",
            importedOgg && importedMp3 && oggPath == "Assets/Sounds/wind.ogg" && mp3Path == "Assets/Sounds/voice.mp3", oggImportError ?? mp3ImportError);
        report.Check("M1 files: OGG and MP3 sounds are listed with the WAV ones",
            AudioEngine.ProjectSounds(root).SequenceEqual(["Assets/Sounds/door 2.wav", "Assets/Sounds/door.wav", "Assets/Sounds/voice.mp3", "Assets/Sounds/wind.ogg"]),
            string.Join(", ", AudioEngine.ProjectSounds(root)));
        var oggLoaded = engine.TryGetClip(root, "Assets/Sounds/wind.ogg", out var oggClip, out var oggLoadError);
        var mp3Loaded = engine.TryGetClip(root, "Assets/Sounds/voice.mp3", out var mp3Clip, out var mp3LoadError);
        report.Check("M1 files: the engine decodes project OGG and MP3 sounds", oggLoaded && mp3Loaded && oggClip!.Channels == 2 && mp3Clip!.Channels == 1,
            oggLoadError ?? mp3LoadError);
        File.WriteAllBytes(Path.Combine(dir, "broken.ogg"), [.. "OggS"u8, 0, 0, 1, 2, 3]);
        File.WriteAllText(Path.Combine(dir, "broken.mp3"), "this is not an mp3 file at all");
        var brokenOgg = AudioEngine.TryImport(Path.Combine(dir, "broken.ogg"), root, out _, out var brokenOggError);
        var brokenMp3 = AudioEngine.TryImport(Path.Combine(dir, "broken.mp3"), root, out _, out var brokenMp3Error);
        report.Check("M1 files: broken OGG and MP3 files are not imported, and say why", !brokenOgg && !brokenMp3 && brokenOggError is not null && brokenMp3Error is not null,
            $"{brokenOggError} | {brokenMp3Error}");
    }

    // OGG Vorbis and MP3 decoding (NVorbis, NLayer) through AudioClip: rate, channels, length, silence, resampling.
    public static void Compressed(TestReport report)
    {
        var oggOk = AudioClip.TryDecode("wind", ".ogg", AudioFixtures.SilentOgg(345, 1, 44100), out var ogg, out var oggError);
        var expectedOgg = 344 * (AudioFixtures.VorbisShortBlock / 2) / 44100.0;
        report.Check("M1 OGG: a Vorbis stream decodes (mono, 44.1 kHz resampled to 48 kHz, its length, silent)",
            oggOk && ogg!.Channels == 1 && global::System.Math.Abs(ogg.Seconds - expectedOgg) < 0.01 && Peak(ogg) < 1e-5f,
            ogg is null ? oggError : FormattableString.Invariant($"{ogg.Seconds:0.0000} s (expected {expectedOgg:0.0000}), peak {Peak(ogg)}"));
        var oggStereo = AudioClip.TryDecode("wind2", ".ogg", AudioFixtures.SilentOgg(100, 2, 48000), out var ogg2, out _);
        report.Check("M1 OGG: a stereo Vorbis stream stays stereo", oggStereo && ogg2!.Channels == 2);

        var mp3Ok = AudioClip.TryDecode("voice", ".mp3", AudioFixtures.SilentMp3(40, stereo: true), out var mp3, out var mp3Error);
        var expectedMp3 = 40 * AudioFixtures.Mp3FrameSamples / (double)AudioFixtures.Mp3Rate;
        var frame = AudioFixtures.Mp3FrameSamples / (double)AudioFixtures.Mp3Rate;
        report.Check("M1 MP3: MPEG-1 Layer III decodes (stereo, 44.1 kHz resampled, its length within a frame, silent)",
            mp3Ok && mp3!.Channels == 2 && global::System.Math.Abs(mp3.Seconds - expectedMp3) <= frame + 1e-6 && Peak(mp3) < 1e-5f,
            mp3 is null ? mp3Error : FormattableString.Invariant($"{mp3.Seconds:0.0000} s (expected {expectedMp3:0.0000}), peak {Peak(mp3)}"));
        var mono = AudioClip.TryDecode("voice2", ".mp3", AudioFixtures.SilentMp3(20, stereo: false), out var mp3Mono, out _);
        report.Check("M1 MP3: a mono MP3 stays mono", mono && mp3Mono!.Channels == 1);

        var garbage = new byte[2048];
        new Random(3).NextBytes(garbage);
        var badOgg = AudioClip.TryDecode("x", ".ogg", garbage, out _, out var badOggError);
        var badMp3 = AudioClip.TryDecode("x", ".mp3", "not an mp3"u8.ToArray(), out _, out var badMp3Error);
        var flac = AudioClip.TryDecode("x", ".flac", garbage, out _, out var flacError);
        report.Check("M1 OGG/MP3: random bytes, a text file and FLAC are refused with a reason (no exception)",
            !badOgg && !badMp3 && !flac && badOggError is not null && badMp3Error is not null && flacError!.Contains("WAV, OGG (Vorbis) and MP3", StringComparison.Ordinal),
            $"{badOggError} | {badMp3Error} | {flacError}");
    }

    private static float Peak(AudioClip clip)
    {
        var peak = 0f;
        foreach (var s in clip.Samples)
        {
            peak = MathF.Max(peak, MathF.Abs(s));
        }

        return peak;
    }

    private const string Probe = """
        local frames = 0
        local s
        function Start()
          chk("audio_global", type(Audio) == "table" and tostring(Audio) == "Audio")
          s = Audio.Play("Assets/Sounds/tone.wav", { Volume = 0.5, Loop = true, Bus = "Music" })
          chk("play_returns_sound", s ~= nil and s.IsPlaying == true and s.Volume == 0.5 and s.Loop == true and s.Bus == "Music")
          chk("sound_length_path", math.abs(s.Length - 0.5) < 0.001 and s.Path == "Assets/Sounds/tone.wav")
          s.Volume = 0.25
          s.Pitch = 2
          chk("sound_set", s.Volume == 0.25 and s.Pitch == 2)
          chk("sound_readonly", not pcall(function() s.IsPlaying = false end) and not pcall(function() s.Length = 3 end))
          chk("sound_bad_member", not pcall(function() return s.Wobble end))
          local at = Audio.PlayAt("Assets/Sounds/tone.wav", Vector3.new(10, 0, 0), { MaxDistance = 50 })
          chk("playat_position", at.Position ~= nil and at.Position.x == 10)
          at.Position = nil
          chk("position_cleared", at.Position == nil)
          at:Stop()
          chk("stopped", at.IsPlaying == false)
          chk("missing_refused", not pcall(function() Audio.Play("Assets/Sounds/none.wav") end))
          chk("outside_refused", not pcall(function() Audio.Play("../x.wav") end))
          chk("flac_refused", not pcall(function() Audio.Play("Assets/Sounds/x.flac") end))
          local og = Audio.Play("Assets/Sounds/quiet.ogg", { Volume = 0.2 })
          local mp = Audio.Play("Assets/Sounds/quiet.mp3", { Volume = 0.2 })
          chk("ogg_mp3_play", og.IsPlaying == true and mp.IsPlaying == true and og.Length > 0.9 and mp.Length > 0.9)
          og:Stop()
          mp:Stop()
          chk("option_refused", not pcall(function() Audio.Play("Assets/Sounds/tone.wav", { Speed = 2 }) end))
          chk("bad_bus_refused", not pcall(function() Audio.Play("Assets/Sounds/tone.wav", { Bus = "Nope" }) end))
          chk("preload", Audio.Preload("Assets/Sounds/tone.wav") == true)
          Audio.SetBusVolume("Music", 0.3)
          chk("bus_volume", math.abs(Audio.GetBusVolume("Music") - 0.3) < 1e-6)
          Audio.CreateBus("Voices")
          local buses = Audio.GetBuses()
          chk("buses", buses[1] == "Master" and buses[#buses] == "Voices")
          Audio.SetBusEffect("Music", "Reverb", { Room = 0.8, Mix = 0.3 })
          Audio.SetBusEffect("Music", "LowPass", { Cutoff = 800 })
          Audio.SetBusEffect("Music", "LowPass", nil)
          chk("effect_unknown_refused", not pcall(function() Audio.SetBusEffect("Music", "Flanger", {}) end))
          local listed = Audio.GetSounds()
          chk("sounds_listed", #listed == 3 and listed[1] == "Assets/Sounds/quiet.mp3" and listed[2] == "Assets/Sounds/quiet.ogg" and listed[3] == "Assets/Sounds/tone.wav")
          chk("audio_readonly", not pcall(function() Audio.Play = nil end))

          local horn = Scene.Find("Horn")
          chk("part_sound_from_scene", horn.Sound ~= nil and horn.Sound.Clip == "Assets/Sounds/tone.wav" and horn.Sound.IsPlaying == true)
          local box = Scene.Find("Box")
          chk("no_sound_is_nil", box.Sound == nil)
          local snd = box:AddSound("Assets/Sounds/tone.wav", { Volume = 0.7, Loop = true, MaxDistance = 80 })
          chk("addsound", snd ~= nil and math.abs(snd.Volume - 0.7) < 1e-6 and snd.Loop == true and snd.MaxDistance == 80 and snd.IsPlaying == false)
          snd:Play()
          chk("partsound_play", box.Sound.IsPlaying == true)
          chk("partsound_bus_refused", not pcall(function() snd.Bus = "Nope" end))
          snd.Bus = "ambient"
          chk("partsound_bus_any_case", snd.Bus == "Ambient")
          chk("addsound_bad_option", not pcall(function() box:AddSound("Assets/Sounds/tone.wav", { Speed = 1 }) end))
        end
        function Update()
          frames = frames + 1
          if frames == 3 then
            local box = Scene.Find("Box")
            box.Sound:Stop()
            chk("partsound_stop", box.Sound.IsPlaying == false)
            box:RemoveSound()
            chk("removesound", box.Sound == nil)
          end
        end
        """;

    private static readonly string[] Expected =
    [
        "audio_global", "play_returns_sound", "sound_length_path", "sound_set", "sound_readonly", "sound_bad_member", "playat_position",
        "position_cleared", "stopped", "missing_refused", "outside_refused", "flac_refused", "ogg_mp3_play", "option_refused", "bad_bus_refused", "preload",
        "bus_volume", "buses", "effect_unknown_refused", "sounds_listed", "audio_readonly", "part_sound_from_scene", "no_sound_is_nil",
        "addsound", "partsound_play", "partsound_bus_refused", "partsound_bus_any_case", "addsound_bad_option", "partsound_stop", "removesound"
    ];

    public static void Lua(TestReport report, string dir)
    {
        var root = GameplayV5Checks.Project(dir, ("ProbeAudio", Probe));
        var sounds = Path.Combine(root, "Assets", "Sounds");
        Directory.CreateDirectory(sounds);
        File.WriteAllBytes(Path.Combine(sounds, "tone.wav"), Wav(Sine(440f, 0.5, 48000), 1, 48000, 16));
        File.WriteAllBytes(Path.Combine(sounds, "quiet.ogg"), AudioFixtures.SilentOgg(345, 1, 44100));
        File.WriteAllBytes(Path.Combine(sounds, "quiet.mp3"), AudioFixtures.SilentMp3(40, stereo: false));
        var workspace = new Workspace();
        var box = GameplayV5Checks.Add(workspace, "Box", new Vector3(0f, 2f, 0f), new Vector3(2f, 2f, 2f), true);
        var horn = GameplayV5Checks.Add(workspace, "Horn", new Vector3(30f, 2f, 0f), new Vector3(1f, 1f, 1f), true);
        horn.Sound = new PartSound { Clip = "Assets/Sounds/tone.wav", Loop = true, MaxDistance = 100f };
        GameplayV5Checks.AddProbe(workspace, "ProbeAudio");

        var output = new NullAudioOutput();
        using var engine = new AudioEngine(output);
        var log = new OutputLog();
        var faults = new List<PlayScriptFault>();
        var play = new PlayModeController { Output = log, CameraHost = new StubCamera(), PhysicsEnvironment = LuaV4Demo.Baseplate(), AudioEngine = engine };
        if (!play.TryStart(root, workspace, [], null, out var error))
        {
            report.Check("M1 Lua: Play starts", false, error);
            return;
        }

        faults.AddRange(play.TakeNewFaults());
        var block = new float[1024];
        var voicesDuring = 0;
        for (var i = 0; i < 6; i++)
        {
            Step(play, 1, faults);
            output.Pump(block, 512);
            voicesDuring = global::System.Math.Max(voicesDuring, engine.Mixer.VoiceCount);
        }

        AssertLuaChecks(report, "M1 Lua", log, Expected);
        AssertNoFaults(report, "M1 Lua", faults);

        // The horn follows its Part: moved away beyond its MaxDistance, it falls silent at the listener (origin).
        engine.SetListener(Vector3.Zero, new Vector3(0f, 0f, -1f), new Vector3(0f, 1f, 0f));
        engine.Mixer.SetBusVolume("Music", 0f); // only the horn is heard (the looping script sound is on Music)
        horn.Position = new Vector3(30f, 2f, 0f);
        Step(play, 1, faults);
        output.Pump(block, 512);
        var near = Rms(block, 0) + Rms(block, 1);
        horn.Position = new Vector3(500f, 2f, 0f);
        Step(play, 1, faults);
        output.Pump(block, 512);
        var far = Rms(block, 0) + Rms(block, 1);
        report.Check("M1 Lua: a Part's sound follows its Part (heard near, silent beyond MaxDistance)", near > 0.01 && far == 0d,
            string.Create(CultureInfo.InvariantCulture, $"near {near:0.000}, far {far:0.000}"));
        play.Stop(workspace);
        play.Dispose();
        report.Check("M1 Lua: Stop stops every sound and restores the scene (the box has no sound, the horn keeps its own)",
            engine.Mixer.VoiceCount == 0 && voicesDuring >= 2 && box.Sound is null && horn.Sound is { Loop: true } && engine.Mixer.BusNames.Count == 5
            && engine.Mixer.Bus("Music")!.Volume == 1f,
            $"{engine.Mixer.VoiceCount} voices after, {voicesDuring} during, buses {string.Join(",", engine.Mixer.BusNames)}");
    }

    public static void Saving(TestReport report)
    {
        var part = new Part("Speaker", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true);
        var plain = Wisko.Engine.World.SceneFile.ToJson([part]);
        part.Sound = new PartSound { Clip = "Assets/Sounds/hum.wav", Loop = true, Volume = 0.6f, Bus = "Ambient" };
        var json = Wisko.Engine.World.SceneFile.ToJson([part]);
        report.Check("M1 save: a Part without a sound writes no Sound key; one with a sound writes only what differs",
            !plain.Contains("Sound", StringComparison.Ordinal) && json.Contains("\"Sound\"", StringComparison.Ordinal)
            && json.Contains("Assets/Sounds/hum.wav", StringComparison.Ordinal) && !json.Contains("Pitch", StringComparison.Ordinal)
            && !json.Contains("PlayOnStart", StringComparison.Ordinal), json);
        var dir = Path.Combine(Path.GetTempPath(), "wisko-m1-save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var workspace = new Workspace();
            workspace.AddPart(part);
            var path = Path.Combine(dir, "Scene.json");
            Wisko.Engine.World.SceneFile.TrySave(workspace, path, out _);
            Wisko.Engine.World.SceneFile.TryLoad(path, out var parts, out var error);
            report.Check("M1 save: a Part's sound survives save and load", parts.FirstOrDefault()?.Sound == part.Sound, error);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    // The real Windows device, silent (Master 0): it opens, the device thread keeps it fed, it closes.
    public static void Device(TestReport report)
    {
        using var engine = AudioEngine.CreateDefault();
        if (engine.Output is NullAudioOutput)
        {
            TestReport.Info("M1 device: no sound device on this machine (or not Windows); the device check is skipped");
            return;
        }

        engine.Mixer.SetBusVolume(AudioMixer.MasterBus, 0f);
        var clip = AudioClip.FromSamples("tone", Sine(440f, 1.0, Rate), 1, Rate);
        engine.Mixer.Play(clip, new AudioPlayOptions { Loop = true });
        var before = engine.Output.BlocksWritten;
        var watch = Stopwatch.StartNew();
        Thread.Sleep(1000);
        var blocks = engine.Output.BlocksWritten - before;
        var seconds = watch.Elapsed.TotalSeconds;
        var expected = seconds * Rate / 512;
        TestReport.Info(string.Create(CultureInfo.InvariantCulture,
            $"M1 device: {engine.Output.Name}: {blocks} blocks of 512 frames in {seconds:0.00} s (expected about {expected:0}), {engine.Output.Underruns} underruns, {engine.Output.LatencySeconds * 1000:0} ms queued"));
        report.Check("M1 device: the Windows sound device plays the mixer continuously (blocks at the real rate, master volume 0)",
            engine.Output.IsActive && blocks >= expected * 0.9 && blocks <= expected * 1.1 + 8, $"{blocks} blocks, expected {expected:0}");
    }
}
