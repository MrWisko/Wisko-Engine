using System.Runtime.InteropServices;

namespace Wisko.Engine.Audio;

/// <summary>
/// macOS output through AudioToolbox's AudioQueue (part of macOS; no package): 32-bit float stereo at 48 kHz, three
/// buffers of 1024 frames refilled from AudioToolbox's own thread. VALIDATION PENDING: written and compiled on Windows,
/// never run on a Mac; used only when WISKO_AUDIO_MACOS=on.
/// </summary>
public sealed class MacAudioQueueOutput : IAudioOutput
{
    private const string AudioToolbox = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    private const int Buffers = 3;
    private const int FramesPerBuffer = 1024;
    private const uint FormatLinearPcm = 0x6C70636D; // 'lpcm'
    private const uint FlagIsFloat = 1;
    private const uint FlagIsPacked = 8;

    private readonly IntPtr[] _buffers = new IntPtr[Buffers];
    private readonly float[] _mix = new float[FramesPerBuffer * 2];
    private readonly OutputCallback _callback;
    private GCHandle _self;
    private IntPtr _queue;
    private AudioMixer? _mixer;
    private volatile bool _running;

    public MacAudioQueueOutput() => _callback = OnBufferDone;

    public string Name => "macOS AudioQueue";

    public bool IsActive => _running;

    public int Underruns => 0;

    public long BlocksWritten { get; private set; }

    public double LatencySeconds => Buffers * FramesPerBuffer / (double)AudioMixer.SampleRate;

    public bool TryOpen(out string? error)
    {
        error = null;
        if (!OperatingSystem.IsMacOS())
        {
            error = "AudioQueue exists on macOS only";
            return false;
        }

        var format = new StreamDescription
        {
            mSampleRate = AudioMixer.SampleRate, mFormatID = FormatLinearPcm, mFormatFlags = FlagIsFloat | FlagIsPacked,
            mBytesPerPacket = 8, mFramesPerPacket = 1, mBytesPerFrame = 8, mChannelsPerFrame = 2, mBitsPerChannel = 32
        };
        _self = GCHandle.Alloc(this);
        var status = AudioQueueNewOutput(ref format, _callback, GCHandle.ToIntPtr(_self), IntPtr.Zero, IntPtr.Zero, 0, out _queue);
        if (status != 0)
        {
            error = $"AudioQueueNewOutput failed (OSStatus {status})";
            _self.Free();
            return false;
        }

        for (var i = 0; i < Buffers; i++)
        {
            status = AudioQueueAllocateBuffer(_queue, FramesPerBuffer * 8, out _buffers[i]);
            if (status != 0)
            {
                error = $"AudioQueueAllocateBuffer failed (OSStatus {status})";
                return false;
            }
        }

        return true;
    }

    public void Start(AudioMixer mixer)
    {
        if (_queue == IntPtr.Zero || _running)
        {
            return;
        }

        _mixer = mixer;
        _running = true;
        foreach (var buffer in _buffers)
        {
            Fill(buffer);
            AudioQueueEnqueueBuffer(_queue, buffer, 0, IntPtr.Zero);
        }

        AudioQueueStart(_queue, IntPtr.Zero);
    }

    private static void OnBufferDone(IntPtr user, IntPtr queue, IntPtr buffer)
    {
        if (GCHandle.FromIntPtr(user).Target is not MacAudioQueueOutput self || !self._running)
        {
            return;
        }

        self.Fill(buffer);
        AudioQueueEnqueueBuffer(queue, buffer, 0, IntPtr.Zero);
    }

    private void Fill(IntPtr buffer)
    {
        try
        {
            _mixer?.Render(_mix, FramesPerBuffer);
        }
        catch (Exception)
        {
            Array.Clear(_mix);
        }

        // AudioQueueBuffer: mAudioDataBytesCapacity (uint32), then mAudioData (pointer), mAudioDataByteSize (uint32).
        var data = Marshal.ReadIntPtr(buffer, IntPtr.Size);
        Marshal.Copy(_mix, 0, data, _mix.Length);
        Marshal.WriteInt32(buffer, IntPtr.Size * 2, FramesPerBuffer * 8);
        BlocksWritten++;
    }

    public void Dispose()
    {
        _running = false;
        if (_queue != IntPtr.Zero)
        {
            AudioQueueStop(_queue, true);
            AudioQueueDispose(_queue, true);
            _queue = IntPtr.Zero;
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void OutputCallback(IntPtr user, IntPtr queue, IntPtr buffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct StreamDescription
    {
        public double mSampleRate;
        public uint mFormatID;
        public uint mFormatFlags;
        public uint mBytesPerPacket;
        public uint mFramesPerPacket;
        public uint mBytesPerFrame;
        public uint mChannelsPerFrame;
        public uint mBitsPerChannel;
        public uint mReserved;
    }

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueNewOutput(ref StreamDescription format, OutputCallback callback, IntPtr user, IntPtr runLoop, IntPtr runLoopMode, uint flags, out IntPtr queue);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueAllocateBuffer(IntPtr queue, uint byteSize, out IntPtr buffer);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueEnqueueBuffer(IntPtr queue, IntPtr buffer, uint packetDescriptionCount, IntPtr packetDescriptions);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueStart(IntPtr queue, IntPtr startTime);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueStop(IntPtr queue, bool immediate);

    [DllImport(AudioToolbox)]
    private static extern int AudioQueueDispose(IntPtr queue, bool immediate);
}
