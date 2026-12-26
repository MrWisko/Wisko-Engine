namespace Wisko.Engine.Audio;

/// <summary>
/// OGG Vorbis and MP3 decoding (owner-approved dependencies): NVorbis 0.10.5 and NLayer 3.0.1, both MIT,
/// managed code only (THIRD-PARTY-NOTICES.md). A whole file is decoded into memory, like WAV, with the same limits:
/// 10 minutes, more than two channels folded into stereo, resampled to the mixer's rate.
/// </summary>
public sealed partial class AudioClip
{
    /// <summary>The sound files Wisko plays, by extension (lower case, with the dot).</summary>
    public static readonly IReadOnlyList<string> SupportedExtensions = [".wav", ".ogg", ".mp3"];

    /// <summary>"WAV, OGG (Vorbis) and MP3": for messages.</summary>
    public const string SupportedFormatsText = "WAV, OGG (Vorbis) and MP3";

    public static bool IsSupportedFile(string path) =>
        SupportedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Reads a sound file of any supported format (chosen by its extension).</summary>
    public static bool TryLoad(string path, out AudioClip? clip, out string? error)
    {
        clip = null;
        try
        {
            var bytes = File.ReadAllBytes(path);
            return TryDecode(Path.GetFileNameWithoutExtension(path), Path.GetExtension(path), bytes, out clip, out error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"could not read the file ({ex.Message})";
            return false;
        }
    }

    /// <summary>Decodes a sound file's bytes; <paramref name="extension"/> (".wav", ".ogg", ".mp3") says which format.</summary>
    public static bool TryDecode(string name, string extension, byte[] data, out AudioClip? clip, out string? error) =>
        extension.ToLowerInvariant() switch
        {
            ".wav" => TryDecodeWav(name, data, out clip, out error),
            ".ogg" => TryDecodeOgg(name, data, out clip, out error),
            ".mp3" => TryDecodeMp3(name, data, out clip, out error),
            _ => Refuse($"Wisko plays {SupportedFormatsText} files, not \"{extension}\"", out clip, out error)
        };

    /// <summary>Decodes an OGG Vorbis file (other codecs in an OGG container, such as Opus, are refused).</summary>
    public static bool TryDecodeOgg(string name, byte[] data, out AudioClip? clip, out string? error)
    {
        clip = null;
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            using var reader = new NVorbis.VorbisReader(stream, closeOnDispose: false);
            var channels = reader.Channels;
            var rate = reader.SampleRate;
            if (channels <= 0 || rate <= 0)
            {
                return Refuse("not a playable OGG Vorbis file", out clip, out error);
            }

            var total = reader.TotalSamples;
            if (total > 0 && total / (double)rate > MaxSeconds)
            {
                return Refuse($"the sound is longer than {MaxSeconds / 60:0} minutes", out clip, out error);
            }

            var samples = ReadAll((buffer, count) => reader.ReadSamples(buffer, 0, count), channels, rate, out var tooLong);
            if (tooLong)
            {
                return Refuse($"the sound is longer than {MaxSeconds / 60:0} minutes", out clip, out error);
            }

            return Finish(name, samples, channels, rate, "OGG", out clip, out error);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException or EndOfStreamException
            or NotSupportedException or IndexOutOfRangeException)
        {
            return Refuse($"not a playable OGG Vorbis file ({ex.Message})", out clip, out error);
        }
    }

    /// <summary>Decodes an MP3 file (MPEG-1/2/2.5 Layer III; Layer I and II too).</summary>
    public static bool TryDecodeMp3(string name, byte[] data, out AudioClip? clip, out string? error)
    {
        clip = null;
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            using var reader = new NLayer.MpegFile(stream);
            var channels = reader.Channels;
            var rate = reader.SampleRate;
            if (channels <= 0 || rate <= 0)
            {
                return Refuse("not a playable MP3 file", out clip, out error);
            }

            var samples = ReadAll((buffer, count) => reader.ReadSamples(buffer, 0, count), channels, rate, out var tooLong);
            if (tooLong)
            {
                return Refuse($"the sound is longer than {MaxSeconds / 60:0} minutes", out clip, out error);
            }

            return Finish(name, samples, channels, rate, "MP3", out clip, out error);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException or EndOfStreamException
            or NotSupportedException or IndexOutOfRangeException or NullReferenceException)
        {
            return Refuse($"not a playable MP3 file ({ex.Message})", out clip, out error);
        }
    }

    // Reads interleaved float samples until the decoder has no more (stopping past the 10-minute limit).
    private static float[] ReadAll(Func<float[], int, int> read, int channels, int rate, out bool tooLong)
    {
        tooLong = false;
        var limit = (long)(MaxSeconds * rate) * channels;
        var buffer = new float[16384 - 16384 % channels];
        var all = new List<float>();
        while (true)
        {
            var got = read(buffer, buffer.Length);
            if (got <= 0)
            {
                break;
            }

            all.AddRange(buffer.AsSpan(0, got));
            if (all.Count > limit)
            {
                tooLong = true;
                break;
            }
        }

        return all.ToArray();
    }

    // Folds more than two channels into stereo (even channels left, odd right; as WAV) and resamples.
    private static bool Finish(string name, float[] interleaved, int channels, int rate, string format, out AudioClip? clip, out string? error)
    {
        error = null;
        var frames = interleaved.Length / channels;
        if (frames == 0)
        {
            return Refuse($"the {format} file has no sound in it", out clip, out error);
        }

        var outChannels = channels == 1 ? 1 : 2;
        float[] samples;
        if (channels == outChannels)
        {
            samples = frames * channels == interleaved.Length ? interleaved : interleaved[..(frames * channels)];
        }
        else
        {
            samples = new float[frames * 2];
            var perSide = global::System.Math.Max(1, channels / 2);
            for (var f = 0; f < frames; f++)
            {
                float left = 0f, right = 0f;
                for (var c = 0; c < channels; c++)
                {
                    if (c % 2 == 0)
                    {
                        left += interleaved[f * channels + c];
                    }
                    else
                    {
                        right += interleaved[f * channels + c];
                    }
                }

                samples[f * 2] = left / perSide;
                samples[f * 2 + 1] = right / perSide;
            }
        }

        clip = new AudioClip(name, Resample(samples, outChannels, rate, AudioMixer.SampleRate), outChannels);
        return true;
    }

    private static bool Refuse(string message, out AudioClip? clip, out string? error)
    {
        clip = null;
        error = message;
        return false;
    }
}
