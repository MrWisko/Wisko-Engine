using System.Text;

namespace Wisko.Tests.Checks;

/// <summary>
/// Small, valid OGG Vorbis and MP3 files made by the tests themselves, so no third-party recording is needed. Both
/// decode to silence (an MP3 frame whose side information carries no data; Vorbis audio packets whose floor marks the
/// channel unused). They check Wisko's wiring around the decoders (format detection, rate, channels, length,
/// resampling); the decoders' own correctness is their projects' tests.
/// </summary>
internal static class AudioFixtures
{
    // ---- MP3: MPEG-1 Layer III, 44.1 kHz, 128 kbit/s, no CRC; each frame is 1152 samples per channel ----

    public const int Mp3Rate = 44100;
    public const int Mp3FrameSamples = 1152;

    public static byte[] SilentMp3(int frames, bool stereo)
    {
        const int frameBytes = 144 * 128000 / Mp3Rate;    // 417 (no padding)
        var data = new byte[frames * frameBytes];
        for (var f = 0; f < frames; f++)
        {
            var o = f * frameBytes;
            data[o] = 0xFF;
            data[o + 1] = 0xFB;                                  // sync, MPEG-1, Layer III, no CRC
            data[o + 2] = 0x90;                                  // 128 kbit/s, 44.1 kHz, no padding
            data[o + 3] = stereo ? (byte)0x00 : (byte)0xC0;      // stereo or mono
            // Side information and main data stay zero: no bits for any granule, so silence.
        }

        return data;
    }

    // ---- OGG Vorbis: a minimal valid stream (one codebook, floor 1, residue 0, one mapping and mode) ----

    public const int VorbisShortBlock = 256;

    /// <summary>A silent Vorbis stream of <paramref name="audioPackets"/> short blocks (128 samples each after the first).</summary>
    public static byte[] SilentOgg(int audioPackets, int channels, int rate)
    {
        var identification = Identification(channels, rate);
        var comment = Comment();
        var setup = Setup();
        var audio = new byte[audioPackets][];
        for (var i = 0; i < audioPackets; i++)
        {
            var w = new BitWriter();
            w.Write(0, 1);                 // audio packet
            // One mode: no mode bits. Short block: no window flags.
            for (var c = 0; c < channels; c++)
            {
                w.Write(0, 1);             // floor 1 "nonzero" = 0: this channel is unused (silent)
            }

            audio[i] = w.ToArray();
        }

        var pages = new MemoryStream();
        var sequence = 0;
        const uint serial = 0x57495343;   // "WISC"
        WritePage(pages, [identification], 0, serial, sequence++, bos: true, eos: false);
        WritePage(pages, [comment, setup], 0, serial, sequence++, bos: false, eos: false);
        var produced = 0L;
        for (var start = 0; start < audio.Length; start += 200)
        {
            var count = global::System.Math.Min(200, audio.Length - start);
            for (var k = 0; k < count; k++)
            {
                produced += start + k == 0 ? 0 : VorbisShortBlock / 2;
            }

            WritePage(pages, audio.Skip(start).Take(count).ToArray(), produced, serial, sequence++, bos: false, eos: start + count >= audio.Length);
        }

        return pages.ToArray();
    }

    private static byte[] Identification(int channels, int rate)
    {
        var s = new MemoryStream();
        var w = new BinaryWriter(s);
        w.Write((byte)1);
        w.Write("vorbis"u8);
        w.Write(0u);                      // version
        w.Write((byte)channels);
        w.Write((uint)rate);
        w.Write(0);                       // bitrate maximum, nominal, minimum
        w.Write(0);
        w.Write(0);
        w.Write((byte)((11 << 4) | 8));   // block sizes 256 and 2048
        w.Write((byte)1);                 // framing
        return s.ToArray();
    }

    private static byte[] Comment()
    {
        var s = new MemoryStream();
        var w = new BinaryWriter(s);
        var vendor = Encoding.ASCII.GetBytes("Wisko test fixture");
        w.Write((byte)3);
        w.Write("vorbis"u8);
        w.Write((uint)vendor.Length);
        w.Write(vendor);
        w.Write(0u);                      // no user comments
        w.Write((byte)1);                 // framing
        return s.ToArray();
    }

    private static byte[] Setup()
    {
        var w = new BitWriter();
        foreach (var b in "\u0005vorbis"u8.ToArray())
        {
            w.Write(b, 8);
        }

        // One codebook: 1 dimension, 2 entries of length 1 (a complete code), no lookup.
        w.Write(0, 8);                    // codebooks - 1
        w.Write(0x564342, 24);            // sync
        w.Write(1, 16);                   // dimensions
        w.Write(2, 24);                   // entries
        w.Write(0, 1);                    // not ordered
        w.Write(0, 1);                    // not sparse
        w.Write(0, 5);                    // entry 0: length 1
        w.Write(0, 5);                    // entry 1: length 1
        w.Write(0, 4);                    // lookup type 0
        // Time domain transforms (placeholders).
        w.Write(0, 6);
        w.Write(0, 16);
        // One floor, type 1, no partitions, multiplier 1, range bits 7 (x list 0 and 128).
        w.Write(0, 6);
        w.Write(1, 16);
        w.Write(0, 5);                    // partitions
        w.Write(0, 2);                    // multiplier - 1
        w.Write(7, 4);                    // range bits
        // One residue, type 0, empty range, one classification (class book 0), no cascade.
        w.Write(0, 6);
        w.Write(0, 16);
        w.Write(0, 24);                   // begin
        w.Write(0, 24);                   // end
        w.Write(0, 24);                   // partition size - 1
        w.Write(0, 6);                    // classifications - 1
        w.Write(0, 8);                    // class book
        w.Write(0, 3);                    // cascade low bits
        w.Write(0, 1);                    // no high bits
        // One mapping, type 0, one submap, no coupling.
        w.Write(0, 6);
        w.Write(0, 16);
        w.Write(0, 1);                    // submaps flag
        w.Write(0, 1);                    // square polar flag
        w.Write(0, 2);                    // reserved
        w.Write(0, 8);                    // submap 0: time (unused)
        w.Write(0, 8);                    //           floor 0
        w.Write(0, 8);                    //           residue 0
        // One mode: short block, window 0, transform 0, mapping 0.
        w.Write(0, 6);
        w.Write(0, 1);
        w.Write(0, 16);
        w.Write(0, 16);
        w.Write(0, 8);
        w.Write(1, 1);                    // framing
        return w.ToArray();
    }

    private static void WritePage(Stream output, byte[][] packets, long granule, uint serial, int sequence, bool bos, bool eos)
    {
        var lacing = new List<byte>();
        foreach (var p in packets)
        {
            var left = p.Length;
            while (left >= 255)
            {
                lacing.Add(255);
                left -= 255;
            }

            lacing.Add((byte)left);
        }

        var page = new MemoryStream();
        var w = new BinaryWriter(page);
        w.Write("OggS"u8);
        w.Write((byte)0);
        w.Write((byte)((bos ? 2 : 0) | (eos ? 4 : 0)));
        w.Write(granule);
        w.Write(serial);
        w.Write((uint)sequence);
        w.Write(0u);                      // CRC, filled in below
        w.Write((byte)lacing.Count);
        w.Write(lacing.ToArray());
        foreach (var p in packets)
        {
            w.Write(p);
        }

        var bytes = page.ToArray();
        var crc = OggCrc(bytes);
        bytes[22] = (byte)crc;
        bytes[23] = (byte)(crc >> 8);
        bytes[24] = (byte)(crc >> 16);
        bytes[25] = (byte)(crc >> 24);
        output.Write(bytes);
    }

    private static uint OggCrc(byte[] data)
    {
        var crc = 0u;
        foreach (var b in data)
        {
            crc ^= (uint)b << 24;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 0x80000000u) != 0 ? (crc << 1) ^ 0x04C11DB7u : crc << 1;
            }
        }

        return crc;
    }

    // Vorbis packs bits least significant first.
    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _bit;

        public void Write(long value, int bits)
        {
            for (var i = 0; i < bits; i++)
            {
                if (_bit == 0)
                {
                    _bytes.Add(0);
                }

                if (((value >> i) & 1) != 0)
                {
                    _bytes[^1] |= (byte)(1 << _bit);
                }

                _bit = (_bit + 1) & 7;
            }
        }

        public byte[] ToArray() => _bytes.Count == 0 ? [0] : _bytes.ToArray();
    }
}
