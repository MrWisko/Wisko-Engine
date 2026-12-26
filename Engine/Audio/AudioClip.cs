using System.Buffers.Binary;

namespace Wisko.Engine.Audio;

/// <summary>
/// A decoded sound: 32-bit float samples at the mixer's rate (<see cref="AudioMixer.SampleRate"/>), one or two
/// interleaved channels. Immutable once loaded, so voices on the mixer thread read it without locks.
/// </summary>
public sealed partial class AudioClip
{
    /// <summary>Clips longer than this (10 minutes) are refused: a whole decoded clip is held in memory.</summary>
    public const double MaxSeconds = 600;

    internal AudioClip(string name, float[] samples, int channels)
    {
        Name = name;
        Samples = samples;
        Channels = channels;
        Frames = samples.Length / channels;
    }

    public string Name { get; }

    /// <summary>Interleaved samples at <see cref="AudioMixer.SampleRate"/>.</summary>
    internal float[] Samples { get; }

    /// <summary>1 (mono) or 2 (stereo).</summary>
    public int Channels { get; }

    /// <summary>Sample frames (one per channel set).</summary>
    public int Frames { get; }

    public double Seconds => Frames / (double)AudioMixer.SampleRate;

    public long Bytes => Samples.Length * 4L;

    /// <summary>A clip from interleaved float samples at <paramref name="sampleRate"/> (resampled to the mixer's rate).</summary>
    public static AudioClip FromSamples(string name, float[] samples, int channels, int sampleRate)
    {
        if (channels is not (1 or 2))
        {
            throw new ArgumentException("A clip has 1 or 2 channels.", nameof(channels));
        }

        if (sampleRate <= 0)
        {
            throw new ArgumentException("The sample rate must be positive.", nameof(sampleRate));
        }

        return new AudioClip(name, Resample(samples, channels, sampleRate, AudioMixer.SampleRate), channels);
    }

    /// <summary>Reads a WAV file (PCM 8, 16, 24 or 32-bit, or 32-bit float; any rate; mono, stereo or more, mixed down to stereo).</summary>
    public static bool TryLoadWav(string path, out AudioClip? clip, out string? error)
    {
        clip = null;
        try
        {
            var bytes = File.ReadAllBytes(path);
            return TryDecodeWav(Path.GetFileNameWithoutExtension(path), bytes, out clip, out error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"could not read the file ({ex.Message})";
            return false;
        }
    }

    /// <summary>Decodes a WAV file's bytes (see <see cref="TryLoadWav"/>).</summary>
    public static bool TryDecodeWav(string name, ReadOnlySpan<byte> data, out AudioClip? clip, out string? error)
    {
        clip = null;
        error = null;
        if (data.Length < 12 || !data[..4].SequenceEqual("RIFF"u8) || !data.Slice(8, 4).SequenceEqual("WAVE"u8))
        {
            error = "not a WAV file (no RIFF/WAVE header)";
            return false;
        }

        int format = 0, channels = 0, rate = 0, bits = 0;
        var dataStart = -1;
        var dataLength = 0;
        var offset = 12;
        while (offset + 8 <= data.Length)
        {
            var id = data.Slice(offset, 4);
            var size = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset + 4, 4));
            var body = offset + 8;
            if (size < 0 || body + size > data.Length)
            {
                // A truncated last chunk (common for data): take what is there.
                size = data.Length - body;
            }

            if (id.SequenceEqual("fmt "u8) && size >= 16)
            {
                format = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(body, 2));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(body + 2, 2));
                rate = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(body + 4, 4));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(body + 14, 2));
                if (format == 0xFFFE && size >= 26)
                {
                    // WAVE_FORMAT_EXTENSIBLE: the sub-format's first two bytes are the real format.
                    format = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(body + 24, 2));
                }
            }
            else if (id.SequenceEqual("data"u8))
            {
                dataStart = body;
                dataLength = size;
                break;
            }

            offset = body + size + (size & 1);
        }

        if (channels <= 0 || rate <= 0 || dataStart < 0)
        {
            error = "the WAV file has no format or no sound data";
            return false;
        }

        if (!((format == 1 && bits is 8 or 16 or 24 or 32) || (format == 3 && bits == 32)))
        {
            error = $"unsupported WAV encoding (format {format}, {bits} bits): use PCM 8/16/24/32-bit or 32-bit float";
            return false;
        }

        var bytesPerSample = bits / 8;
        var frames = dataLength / (bytesPerSample * channels);
        if (frames == 0)
        {
            error = "the WAV file's sound data is empty";
            return false;
        }

        if (frames / (double)rate > MaxSeconds)
        {
            error = $"the sound is longer than {MaxSeconds / 60:0} minutes";
            return false;
        }

        // More than two channels are folded into stereo (even channels left, odd right).
        var outChannels = channels == 1 ? 1 : 2;
        var samples = new float[frames * outChannels];
        var raw = data.Slice(dataStart, frames * bytesPerSample * channels);
        for (var f = 0; f < frames; f++)
        {
            float left = 0f, right = 0f;
            for (var c = 0; c < channels; c++)
            {
                var s = Sample(raw.Slice((f * channels + c) * bytesPerSample, bytesPerSample), format, bits);
                if (c % 2 == 0)
                {
                    left += s;
                }
                else
                {
                    right += s;
                }
            }

            if (outChannels == 1)
            {
                samples[f] = left;
            }
            else
            {
                var perSide = global::System.Math.Max(1, channels / 2);
                samples[f * 2] = left / perSide;
                samples[f * 2 + 1] = right / perSide;
            }
        }

        clip = new AudioClip(name, Resample(samples, outChannels, rate, AudioMixer.SampleRate), outChannels);
        return true;
    }

    private static float Sample(ReadOnlySpan<byte> b, int format, int bits) => (format, bits) switch
    {
        (3, 32) => BinaryPrimitives.ReadSingleLittleEndian(b),
        (_, 8) => (b[0] - 128) / 128f,
        (_, 16) => BinaryPrimitives.ReadInt16LittleEndian(b) / 32768f,
        (_, 24) => ((b[0] | (b[1] << 8) | (b[2] << 16)) << 8 >> 8) / 8388608f,
        _ => BinaryPrimitives.ReadInt32LittleEndian(b) / 2147483648f
    };

    // Linear interpolation to the mixer's rate (good enough for game sounds; no change at equal rates).
    private static float[] Resample(float[] samples, int channels, int from, int to)
    {
        if (from == to)
        {
            return samples;
        }

        var frames = samples.Length / channels;
        var outFrames = (int)global::System.Math.Max(1, (long)frames * to / from);
        var result = new float[outFrames * channels];
        var step = from / (double)to;
        for (var f = 0; f < outFrames; f++)
        {
            var position = f * step;
            var i = (int)position;
            var t = (float)(position - i);
            var j = global::System.Math.Min(i + 1, frames - 1);
            for (var c = 0; c < channels; c++)
            {
                var a = samples[i * channels + c];
                result[f * channels + c] = a + (samples[j * channels + c] - a) * t;
            }
        }

        return result;
    }
}
