using System.Buffers.Binary;
using System.IO.Compression;
using StbImageSharp;

namespace Wisko.Engine.Export;

/// <summary>An RGBA image (8 bits per channel, rows top to bottom).</summary>
public sealed record RgbaImage(int Width, int Height, byte[] Pixels);

/// <summary>
/// The game icon's pictures: one PNG from the project becomes the executable's icon sizes (16 to 256),
/// a Windows .ico (for the installer) and the window's PNG. A picture that is not square is centred on a transparent
/// square. Scaling down averages every source pixel a target pixel covers; scaling up interpolates.
/// </summary>
public static class IconImages
{
    /// <summary>The sizes an executable's icon carries (Explorer picks the best one for each view).</summary>
    public static readonly int[] IconSizes = [256, 128, 64, 48, 32, 24, 16];

    public static RgbaImage DecodePng(byte[] file)
    {
        var decoded = ImageResult.FromMemory(file, ColorComponents.RedGreenBlueAlpha);
        return new RgbaImage(decoded.Width, decoded.Height, decoded.Data);
    }

    /// <summary>The picture centred on a transparent square (unchanged when it is square already).</summary>
    public static RgbaImage Square(RgbaImage image)
    {
        if (image.Width == image.Height)
        {
            return image;
        }

        var size = global::System.Math.Max(image.Width, image.Height);
        var pixels = new byte[size * size * 4];
        var left = (size - image.Width) / 2;
        var top = (size - image.Height) / 2;
        for (var y = 0; y < image.Height; y++)
        {
            Buffer.BlockCopy(image.Pixels, y * image.Width * 4, pixels, ((top + y) * size + left) * 4, image.Width * 4);
        }

        return new RgbaImage(size, size, pixels);
    }

    /// <summary>The picture scaled to <paramref name="width"/> x <paramref name="height"/> (alpha-weighted, so edges stay clean).</summary>
    public static RgbaImage Resize(RgbaImage image, int width, int height)
    {
        if (image.Width == width && image.Height == height)
        {
            return image;
        }

        var result = new byte[width * height * 4];
        var scaleX = image.Width / (double)width;
        var scaleY = image.Height / (double)height;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                double r = 0, g = 0, b = 0, a = 0, weight = 0;
                if (scaleX >= 1.0 && scaleY >= 1.0)
                {
                    // Box filter over the source rectangle this pixel covers (partial pixels weighted by coverage).
                    var x0 = x * scaleX;
                    var x1 = x0 + scaleX;
                    var y0 = y * scaleY;
                    var y1 = y0 + scaleY;
                    for (var sy = (int)y0; sy < global::System.Math.Min(image.Height, (int)global::System.Math.Ceiling(y1)); sy++)
                    {
                        var wy = global::System.Math.Min(y1, sy + 1) - global::System.Math.Max(y0, sy);
                        for (var sx = (int)x0; sx < global::System.Math.Min(image.Width, (int)global::System.Math.Ceiling(x1)); sx++)
                        {
                            var w = wy * (global::System.Math.Min(x1, sx + 1) - global::System.Math.Max(x0, sx));
                            Accumulate(image, sx, sy, w, ref r, ref g, ref b, ref a, ref weight);
                        }
                    }
                }
                else
                {
                    // Bilinear for enlarging.
                    var fx = global::System.Math.Clamp((x + 0.5) * scaleX - 0.5, 0, image.Width - 1);
                    var fy = global::System.Math.Clamp((y + 0.5) * scaleY - 0.5, 0, image.Height - 1);
                    var ix = (int)fx;
                    var iy = (int)fy;
                    var tx = fx - ix;
                    var ty = fy - iy;
                    var ix1 = global::System.Math.Min(ix + 1, image.Width - 1);
                    var iy1 = global::System.Math.Min(iy + 1, image.Height - 1);
                    Accumulate(image, ix, iy, (1 - tx) * (1 - ty), ref r, ref g, ref b, ref a, ref weight);
                    Accumulate(image, ix1, iy, tx * (1 - ty), ref r, ref g, ref b, ref a, ref weight);
                    Accumulate(image, ix, iy1, (1 - tx) * ty, ref r, ref g, ref b, ref a, ref weight);
                    Accumulate(image, ix1, iy1, tx * ty, ref r, ref g, ref b, ref a, ref weight);
                }

                var o = (y * width + x) * 4;
                var alpha = weight > 0 ? a / weight : 0;
                if (a > 0)
                {
                    result[o] = ToByte(r / a);
                    result[o + 1] = ToByte(g / a);
                    result[o + 2] = ToByte(b / a);
                }

                result[o + 3] = ToByte(alpha);
            }
        }

        return new RgbaImage(width, height, result);
    }

    private static void Accumulate(RgbaImage image, int x, int y, double w, ref double r, ref double g, ref double b, ref double a, ref double weight)
    {
        var i = (y * image.Width + x) * 4;
        var alpha = image.Pixels[i + 3] * w;
        r += image.Pixels[i] * alpha;
        g += image.Pixels[i + 1] * alpha;
        b += image.Pixels[i + 2] * alpha;
        a += alpha;
        weight += w;
    }

    private static byte ToByte(double value) => (byte)global::System.Math.Clamp((int)global::System.Math.Round(value), 0, 255);

    /// <summary>The icon's pictures, largest first (each size of <see cref="IconSizes"/>).</summary>
    public static IReadOnlyList<RgbaImage> IconSet(RgbaImage source)
    {
        var square = Square(source);
        return IconSizes.Select(size => Resize(square, size, size)).ToList();
    }

    /// <summary>
    /// One icon picture as stored in an .ico file or an RT_ICON resource: PNG for 256 x 256 (as Windows itself stores it),
    /// a 32-bit DIB with its mask otherwise.
    /// </summary>
    public static byte[] IconEntry(RgbaImage image) => image.Width >= 256 ? EncodePng(image) : EncodeDib(image);

    /// <summary>A Windows .ico file holding <paramref name="images"/>.</summary>
    public static byte[] EncodeIco(IReadOnlyList<RgbaImage> images)
    {
        var entries = images.Select(IconEntry).ToList();
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)images.Count);
        var offset = 6 + 16 * images.Count;
        for (var i = 0; i < images.Count; i++)
        {
            writer.Write((byte)(images[i].Width >= 256 ? 0 : images[i].Width));
            writer.Write((byte)(images[i].Height >= 256 ? 0 : images[i].Height));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(entries[i].Length);
            writer.Write(offset);
            offset += entries[i].Length;
        }

        foreach (var entry in entries)
        {
            writer.Write(entry);
        }

        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>32-bit BITMAPINFOHEADER DIB, rows bottom-up, followed by an all-zero AND mask (the alpha channel decides).</summary>
    public static byte[] EncodeDib(RgbaImage image)
    {
        var maskStride = ((image.Width + 31) / 32) * 4;
        var data = new byte[40 + image.Width * image.Height * 4 + maskStride * image.Height];
        var span = data.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(span, 40);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], image.Width);
        BinaryPrimitives.WriteInt32LittleEndian(span[8..], image.Height * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(span[12..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(span[14..], 32);
        BinaryPrimitives.WriteInt32LittleEndian(span[20..], image.Width * image.Height * 4);
        var o = 40;
        for (var y = image.Height - 1; y >= 0; y--)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var i = (y * image.Width + x) * 4;
                data[o++] = image.Pixels[i + 2];
                data[o++] = image.Pixels[i + 1];
                data[o++] = image.Pixels[i];
                data[o++] = image.Pixels[i + 3];
            }
        }

        return data;
    }

    /// <summary>A PNG file (RGBA, 8 bits per channel, no filtering, zlib-compressed): deterministic for the same pixels.</summary>
    public static byte[] EncodePng(RgbaImage image)
    {
        using var output = new MemoryStream();
        output.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, image.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), image.Height);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA
        WriteChunk(output, "IHDR", header);
        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                var stride = image.Width * 4;
                for (var y = 0; y < image.Height; y++)
                {
                    zlib.WriteByte(0);
                    zlib.Write(image.Pixels, y * stride, stride);
                }
            }

            WriteChunk(output, "IDAT", compressed.ToArray());
        }

        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        output.Write(length);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);
        var crc = Crc32(typeBytes, data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        output.Write(crcBytes);
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }

    private static uint Crc32(byte[] first, byte[] second)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in first)
        {
            c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        }

        foreach (var b in second)
        {
            c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        }

        return c ^ 0xFFFFFFFFu;
    }
}
