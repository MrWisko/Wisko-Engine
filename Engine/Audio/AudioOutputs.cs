using System.Runtime.InteropServices;

namespace Wisko.Engine.Audio;

/// <summary>Where the mixer's sound goes: a sound device, or nowhere (headless, tests).</summary>
public interface IAudioOutput : IDisposable
{
    /// <summary>"Windows waveOut", "macOS AudioQueue", "None".</summary>
    string Name { get; }

    /// <summary>Whether a device is playing the mixer.</summary>
    bool IsActive { get; }

    /// <summary>Times the device ran out of sound because the mixer was late (each is an audible gap).</summary>
    int Underruns { get; }

    /// <summary>Blocks handed to the device.</summary>
    long BlocksWritten { get; }

    /// <summary>Seconds of sound queued ahead of the speaker (the output's latency).</summary>
    double LatencySeconds { get; }

    void Start(AudioMixer mixer);
}

/// <summary>No device: nothing is heard. <see cref="Pump"/> renders on demand (tests and headless Play).</summary>
public sealed class NullAudioOutput : IAudioOutput
{
    private AudioMixer? _mixer;

    public string Name => "None";

    public bool IsActive => false;

    public int Underruns => 0;

    public long BlocksWritten { get; private set; }

    public double LatencySeconds => 0d;

    public void Start(AudioMixer mixer) => _mixer = mixer;

    /// <summary>Renders <paramref name="frames"/> frames into <paramref name="stereo"/> as a device would.</summary>
    public void Pump(Span<float> stereo, int frames)
    {
        _mixer?.Render(stereo, frames);
        BlocksWritten++;
    }

    public void Dispose() => _mixer = null;
}

/// <summary>
/// Windows output through winmm's waveOut (part of every Windows; no package): 16-bit stereo at 48 kHz, four queued
/// blocks of 512 frames (about 43 ms ahead), refilled by its own thread when the driver signals a finished block.
/// </summary>
public sealed class WinMmAudioOutput : IAudioOutput
{
    private const int Blocks = 4;
    private const int FramesPerBlock = 512;
    private const uint WaveMapper = 0xFFFFFFFF;
    private const uint CallbackEvent = 0x00050000;
    private const uint WhdrDone = 0x00000001;
    private const uint WhdrPrepared = 0x00000002;

    private readonly IntPtr[] _headers = new IntPtr[Blocks];
    private readonly IntPtr[] _data = new IntPtr[Blocks];
    private readonly bool[] _queued = new bool[Blocks];
    private readonly AutoResetEvent _signal = new(false);
    private readonly float[] _mix = new float[FramesPerBlock * 2];
    private readonly short[] _pcm = new short[FramesPerBlock * 2];
    private IntPtr _device;
    private Thread? _thread;
    private volatile bool _running;
    private AudioMixer? _mixer;

    public string Name => "Windows waveOut";

    public bool IsActive => _running;

    public int Underruns { get; private set; }

    public long BlocksWritten { get; private set; }

    public double LatencySeconds => Blocks * FramesPerBlock / (double)AudioMixer.SampleRate;

    /// <summary>Opens the default device; false (logged) when there is none or it refuses the format.</summary>
    public bool TryOpen(out string? error)
    {
        error = null;
        var format = new WaveFormatEx
        {
            wFormatTag = 1, nChannels = 2, nSamplesPerSec = AudioMixer.SampleRate, wBitsPerSample = 16, nBlockAlign = 4,
            nAvgBytesPerSec = AudioMixer.SampleRate * 4, cbSize = 0
        };
        var result = waveOutOpen(out _device, WaveMapper, ref format, _signal.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CallbackEvent);
        if (result != 0)
        {
            _device = IntPtr.Zero;
            error = $"waveOutOpen failed (MMRESULT {result}): no sound device";
            return false;
        }

        var headerSize = Marshal.SizeOf<WaveHeader>();
        for (var i = 0; i < Blocks; i++)
        {
            _data[i] = Marshal.AllocHGlobal(FramesPerBlock * 4);
            _headers[i] = Marshal.AllocHGlobal(headerSize);
            Marshal.StructureToPtr(new WaveHeader { lpData = _data[i], dwBufferLength = FramesPerBlock * 4 }, _headers[i], false);
            waveOutPrepareHeader(_device, _headers[i], (uint)headerSize);
        }

        return true;
    }

    public void Start(AudioMixer mixer)
    {
        if (_device == IntPtr.Zero || _running)
        {
            return;
        }

        _mixer = mixer;
        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Wisko audio", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    private void Loop()
    {
        var headerSize = (uint)Marshal.SizeOf<WaveHeader>();
        var flagsOffset = Marshal.OffsetOf<WaveHeader>(nameof(WaveHeader.dwFlags)).ToInt32();
        while (_running)
        {
            var finished = 0;
            for (var i = 0; i < Blocks; i++)
            {
                var flags = (uint)Marshal.ReadInt32(_headers[i], flagsOffset);
                if (_queued[i] && (flags & WhdrDone) == 0)
                {
                    continue;
                }

                if (_queued[i])
                {
                    finished++;
                }

                Fill(i);
                Marshal.WriteInt32(_headers[i], flagsOffset, (int)(flags & WhdrPrepared));
                if (waveOutWrite(_device, _headers[i], headerSize) == 0)
                {
                    _queued[i] = true;
                    BlocksWritten++;
                }
            }

            // Every queued block had finished: the device played everything and waited (a gap).
            if (finished == Blocks)
            {
                Underruns++;
            }

            _signal.WaitOne(50);
        }
    }

    private void Fill(int block)
    {
        try
        {
            _mixer!.Render(_mix, FramesPerBlock);
        }
        catch (Exception ex)
        {
            Array.Clear(_mix);
            Console.WriteLine($"[Audio] Mixer failed: {ex.Message}");
        }

        for (var s = 0; s < _pcm.Length; s++)
        {
            _pcm[s] = (short)global::System.Math.Clamp((int)(_mix[s] * 32767f), -32768, 32767);
        }

        Marshal.Copy(_pcm, 0, _data[block], _pcm.Length);
    }

    public void Dispose()
    {
        _running = false;
        _signal.Set();
        _thread?.Join(500);
        if (_device != IntPtr.Zero)
        {
            waveOutReset(_device);
            var headerSize = (uint)Marshal.SizeOf<WaveHeader>();
            for (var i = 0; i < Blocks; i++)
            {
                if (_headers[i] != IntPtr.Zero)
                {
                    waveOutUnprepareHeader(_device, _headers[i], headerSize);
                }
            }

            waveOutClose(_device);
            _device = IntPtr.Zero;
        }

        for (var i = 0; i < Blocks; i++)
        {
            if (_headers[i] != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_headers[i]);
                _headers[i] = IntPtr.Zero;
            }

            if (_data[i] != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_data[i]);
                _data[i] = IntPtr.Zero;
            }
        }

        _signal.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormatEx
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public int nSamplesPerSec;
        public int nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    private static extern int waveOutOpen(out IntPtr device, uint deviceId, ref WaveFormatEx format, IntPtr callback, IntPtr instance, uint flags);

    [DllImport("winmm.dll")]
    private static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    private static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    private static extern int waveOutWrite(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    private static extern int waveOutReset(IntPtr device);

    [DllImport("winmm.dll")]
    private static extern int waveOutClose(IntPtr device);
}
