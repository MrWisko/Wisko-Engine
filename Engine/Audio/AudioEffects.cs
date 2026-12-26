namespace Wisko.Engine.Audio;

/// <summary>A bus effect: processes the bus's interleaved stereo block in place (mixer thread).</summary>
public interface IAudioEffect
{
    /// <summary>"LowPass", "HighPass", "Echo" or "Reverb".</summary>
    string Kind { get; }

    void Process(Span<float> stereo, int frames);

    /// <summary>Forgets its tail (delay lines, filter state): a new start.</summary>
    void Reset();
}

/// <summary>A 12 dB/octave low-pass or high-pass filter (RBJ biquad, Q 0.707) per channel.</summary>
public sealed class FilterEffect : IAudioEffect
{
    private float _b0, _b1, _b2, _a1, _a2;
    private float _l1, _l2, _lo1, _lo2, _r1, _r2, _ro1, _ro2;
    private float _cutoff;

    public FilterEffect(bool highPass, float cutoffHz)
    {
        HighPass = highPass;
        Cutoff = cutoffHz;
    }

    public bool HighPass { get; }

    public string Kind => HighPass ? "HighPass" : "LowPass";

    /// <summary>The corner frequency, 20 Hz to 20 kHz.</summary>
    public float Cutoff
    {
        get => _cutoff;
        set
        {
            _cutoff = global::System.Math.Clamp(float.IsFinite(value) ? value : 1000f, 20f, 20000f);
            var w = 2f * MathF.PI * _cutoff / AudioMixer.SampleRate;
            var cos = MathF.Cos(w);
            var alpha = MathF.Sin(w) / (2f * 0.70710678f);
            var a0 = 1f + alpha;
            if (HighPass)
            {
                _b0 = (1f + cos) / 2f / a0;
                _b1 = -(1f + cos) / a0;
            }
            else
            {
                _b0 = (1f - cos) / 2f / a0;
                _b1 = (1f - cos) / a0;
            }

            _b2 = _b0;
            _a1 = -2f * cos / a0;
            _a2 = (1f - alpha) / a0;
        }
    }

    public void Process(Span<float> stereo, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            var l = stereo[i * 2];
            var lo = _b0 * l + _b1 * _l1 + _b2 * _l2 - _a1 * _lo1 - _a2 * _lo2;
            _l2 = _l1;
            _l1 = l;
            _lo2 = _lo1;
            _lo1 = lo;
            stereo[i * 2] = lo;

            var r = stereo[i * 2 + 1];
            var ro = _b0 * r + _b1 * _r1 + _b2 * _r2 - _a1 * _ro1 - _a2 * _ro2;
            _r2 = _r1;
            _r1 = r;
            _ro2 = _ro1;
            _ro1 = ro;
            stereo[i * 2 + 1] = ro;
        }
    }

    public void Reset() => _l1 = _l2 = _lo1 = _lo2 = _r1 = _r2 = _ro1 = _ro2 = 0f;
}

/// <summary>An echo: the signal again after Delay seconds, fed back by Feedback, mixed in by Mix.</summary>
public sealed class EchoEffect : IAudioEffect
{
    private const float MaxDelaySeconds = 2f;
    private readonly float[] _buffer = new float[(int)(MaxDelaySeconds * AudioMixer.SampleRate) * 2 + 2];
    private int _write;
    private float _delay = 0.3f;
    private float _feedback = 0.35f;
    private float _mix = 0.35f;

    public string Kind => "Echo";

    /// <summary>Seconds between repeats, 0.01 to 2.</summary>
    public float Delay
    {
        get => _delay;
        set => _delay = global::System.Math.Clamp(float.IsFinite(value) ? value : 0.3f, 0.01f, MaxDelaySeconds);
    }

    /// <summary>How much of each repeat comes back, 0 to 0.95.</summary>
    public float Feedback
    {
        get => _feedback;
        set => _feedback = global::System.Math.Clamp(float.IsFinite(value) ? value : 0.35f, 0f, 0.95f);
    }

    /// <summary>The echo's level against the dry signal, 0 to 1.</summary>
    public float Mix
    {
        get => _mix;
        set => _mix = global::System.Math.Clamp(float.IsFinite(value) ? value : 0.35f, 0f, 1f);
    }

    public void Process(Span<float> stereo, int frames)
    {
        var length = _buffer.Length / 2;
        var delayFrames = global::System.Math.Clamp((int)(_delay * AudioMixer.SampleRate), 1, length - 1);
        for (var i = 0; i < frames; i++)
        {
            var read = (_write - delayFrames + length) % length;
            for (var c = 0; c < 2; c++)
            {
                var dry = stereo[i * 2 + c];
                var wet = _buffer[read * 2 + c];
                _buffer[_write * 2 + c] = dry + wet * _feedback;
                stereo[i * 2 + c] = dry + wet * _mix;
            }

            _write = (_write + 1) % length;
        }
    }

    public void Reset()
    {
        Array.Clear(_buffer);
        _write = 0;
    }
}

/// <summary>A small room reverb (Schroeder/Freeverb style: 4 damped combs and 2 all-passes per channel).</summary>
public sealed class ReverbEffect : IAudioEffect
{
    private static readonly int[] CombTunings = [1116, 1188, 1277, 1356];
    private static readonly int[] AllPassTunings = [556, 441];
    private const int StereoSpread = 23;
    private readonly float[][] _combs = new float[8][];
    private readonly float[] _combStore = new float[8];
    private readonly int[] _combIndex = new int[8];
    private readonly float[][] _allPasses = new float[4][];
    private readonly int[] _allPassIndex = new int[4];
    private float _room = 0.5f;
    private float _damping = 0.4f;
    private float _mix = 0.25f;

    public ReverbEffect()
    {
        var scale = AudioMixer.SampleRate / 44100f;
        for (var i = 0; i < 4; i++)
        {
            _combs[i] = new float[(int)(CombTunings[i] * scale)];
            _combs[i + 4] = new float[(int)((CombTunings[i] + StereoSpread) * scale)];
        }

        for (var i = 0; i < 2; i++)
        {
            _allPasses[i] = new float[(int)(AllPassTunings[i] * scale)];
            _allPasses[i + 2] = new float[(int)((AllPassTunings[i] + StereoSpread) * scale)];
        }
    }

    public string Kind => "Reverb";

    /// <summary>Room size 0 (small) to 1 (hall).</summary>
    public float Room
    {
        get => _room;
        set => _room = global::System.Math.Clamp(float.IsFinite(value) ? value : 0.5f, 0f, 1f);
    }

    /// <summary>High-frequency damping 0 (bright) to 1 (dull).</summary>
    public float Damping
    {
        get => _damping;
        set => _damping = global::System.Math.Clamp(float.IsFinite(value) ? value : 0.4f, 0f, 1f);
    }

    /// <summary>The reverb's level against the dry signal, 0 to 1.</summary>
    public float Mix
    {
        get => _mix;
        set => _mix = global::System.Math.Clamp(float.IsFinite(value) ? value : 0.25f, 0f, 1f);
    }

    public void Process(Span<float> stereo, int frames)
    {
        var feedback = 0.7f + _room * 0.28f;
        var damp = _damping * 0.4f;
        for (var i = 0; i < frames; i++)
        {
            var input = (stereo[i * 2] + stereo[i * 2 + 1]) * 0.015f;
            for (var side = 0; side < 2; side++)
            {
                var sum = 0f;
                for (var c = 0; c < 4; c++)
                {
                    var k = side * 4 + c;
                    var line = _combs[k];
                    var output = line[_combIndex[k]];
                    _combStore[k] = output * (1f - damp) + _combStore[k] * damp;
                    line[_combIndex[k]] = input + _combStore[k] * feedback;
                    _combIndex[k] = (_combIndex[k] + 1) % line.Length;
                    sum += output;
                }

                for (var a = 0; a < 2; a++)
                {
                    var k = side * 2 + a;
                    var line = _allPasses[k];
                    var buffered = line[_allPassIndex[k]];
                    var output = -sum + buffered;
                    line[_allPassIndex[k]] = sum + buffered * 0.5f;
                    _allPassIndex[k] = (_allPassIndex[k] + 1) % line.Length;
                    sum = output;
                }

                stereo[i * 2 + side] += sum * _mix * 3f;
            }
        }
    }

    public void Reset()
    {
        foreach (var line in _combs)
        {
            Array.Clear(line);
        }

        foreach (var line in _allPasses)
        {
            Array.Clear(line);
        }

        Array.Clear(_combStore);
    }
}
