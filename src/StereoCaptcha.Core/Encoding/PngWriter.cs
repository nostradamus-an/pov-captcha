using System.Buffers.Binary;
using System.IO.Compression;
using StereoCaptcha.Stereo;

namespace StereoCaptcha.Encoding;

/// <summary>
/// Minimal PNG encoder (indexed colour and 8-bit greyscale) built on <see cref="ZLibStream"/>.
/// Lossless by definition, which a stereogram needs: blurring the dots destroys the stereo correlation.
/// </summary>
public static class PngWriter
{
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Encodes palette indices as an indexed-colour PNG, using the smallest bit depth
    /// (1, 2, 4 or 8) that fits the palette.
    /// </summary>
    public static byte[] WriteIndexed(int width, int height, ReadOnlySpan<byte> indices, Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        CheckSize(width, height, indices.Length);
        int bitDepth = palette.Count switch { <= 2 => 1, <= 4 => 2, <= 16 => 4, _ => 8 };

        using var output = new MemoryStream();
        output.Write(Signature);
        WriteHeader(output, width, height, bitDepth, colorType: 3);
        WriteChunk(output, "PLTE"u8, palette.Rgb);
        WriteImageData(output, width, height, indices, bitDepth);
        WriteChunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    /// <summary>Encodes 8-bit grey levels as a greyscale PNG.</summary>
    public static byte[] WriteGray(int width, int height, ReadOnlySpan<byte> gray)
    {
        CheckSize(width, height, gray.Length);
        using var output = new MemoryStream();
        output.Write(Signature);
        WriteHeader(output, width, height, bitDepth: 8, colorType: 0);
        WriteImageData(output, width, height, gray, bitDepth: 8);
        WriteChunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    private static void CheckSize(int width, int height, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (length != width * height)
        {
            throw new ArgumentException($"Expected {width * height} pixels, got {length}.");
        }
    }

    private static void WriteHeader(Stream output, int width, int height, int bitDepth, byte colorType)
    {
        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..], height);
        ihdr[8] = (byte)bitDepth;
        ihdr[9] = colorType;
        ihdr[10] = 0; // compression: deflate
        ihdr[11] = 0; // filter method: adaptive
        ihdr[12] = 0; // no interlace
        WriteChunk(output, "IHDR"u8, ihdr);
    }

    private static void WriteImageData(Stream output, int width, int height, ReadOnlySpan<byte> pixels, int bitDepth)
    {
        int pixelsPerByte = 8 / bitDepth;
        int rowBytes = (width + pixelsPerByte - 1) / pixelsPerByte;
        var row = new byte[1 + rowBytes]; // leading byte: filter type 0 (none); random dots gain nothing from filters

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            for (int y = 0; y < height; y++)
            {
                Array.Clear(row);
                ReadOnlySpan<byte> src = pixels.Slice(y * width, width);
                for (int x = 0; x < width; x++)
                {
                    int shift = 8 - bitDepth * (x % pixelsPerByte + 1);
                    row[1 + x / pixelsPerByte] |= (byte)(src[x] << shift);
                }
                zlib.Write(row);
            }
        }
        WriteChunk(output, "IDAT"u8, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        output.Write(length);
        output.Write(type);
        output.Write(data);

        uint crc = Crc32.Update(Crc32.Initial, type);
        crc = Crc32.Update(crc, data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, Crc32.Finish(crc));
        output.Write(crcBytes);
    }
}

/// <summary>CRC-32 (ISO-HDLC) as PNG chunks need it.</summary>
internal static class Crc32
{
    public const uint Initial = 0xFFFFFFFFu;

    private static readonly uint[] Table = BuildTable();

    public static uint Update(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte b in data)
        {
            crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return crc;
    }

    public static uint Finish(uint crc) => crc ^ 0xFFFFFFFFu;

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            table[n] = c;
        }
        return table;
    }
}
