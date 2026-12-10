using System.Buffers.Binary;
using System.IO.Compression;

namespace StereoCaptcha.Solver.Imaging;

/// <summary>
/// PNG decoder for what an attacker downloads: greyscale, RGB, indexed and RGBA images with
/// bit depth up to 8, all five row filters, no interlacing. Output is brightness only.
/// </summary>
public static class PngReader
{
    /// <summary>Decodes <paramref name="png"/> into brightness values in [0, 1].</summary>
    /// <exception cref="InvalidDataException">The file is not a PNG this reader supports.</exception>
    public static GrayImage Read(ReadOnlySpan<byte> png)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (png.Length < 8 || !png[..8].SequenceEqual(signature))
        {
            throw new InvalidDataException("Not a PNG file.");
        }

        int pos = 8, width = 0, height = 0, bitDepth = 0, colorType = -1;
        byte[] palette = [];
        using var idat = new MemoryStream();
        while (pos + 8 <= png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png[pos..]);
            ReadOnlySpan<byte> type = png.Slice(pos + 4, 4);
            ReadOnlySpan<byte> data = png.Slice(pos + 8, length);
            pos += 12 + length;

            if (type.SequenceEqual("IHDR"u8))
            {
                width = BinaryPrimitives.ReadInt32BigEndian(data);
                height = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                bitDepth = data[8];
                colorType = data[9];
                if (data[12] != 0)
                {
                    throw new InvalidDataException("Interlaced PNGs are not supported.");
                }
            }
            else if (type.SequenceEqual("PLTE"u8))
            {
                palette = data.ToArray();
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                idat.Write(data);
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                break;
            }
        }

        int channels = colorType switch
        {
            0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4,
            _ => throw new InvalidDataException($"Unsupported PNG colour type {colorType}."),
        };
        if (bitDepth > 8 || (channels > 1 && bitDepth != 8))
        {
            throw new InvalidDataException($"Unsupported PNG bit depth {bitDepth} for colour type {colorType}.");
        }

        idat.Position = 0;
        using var raw = new MemoryStream();
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress))
        {
            zlib.CopyTo(raw);
        }
        byte[] data8 = raw.ToArray();

        int bitsPerPixel = channels * bitDepth;
        int stride = (width * bitsPerPixel + 7) / 8;
        int bpp = Math.Max(1, bitsPerPixel / 8); // filter byte distance
        if (data8.Length < height * (stride + 1))
        {
            throw new InvalidDataException("PNG image data is truncated.");
        }

        var pixels = new float[width * height];
        var prev = new byte[stride];
        var cur = new byte[stride];
        int maxValue = (1 << bitDepth) - 1;
        for (int y = 0; y < height; y++)
        {
            int rowStart = y * (stride + 1);
            Unfilter(data8[rowStart], data8.AsSpan(rowStart + 1, stride), cur, prev, bpp);
            for (int x = 0; x < width; x++)
            {
                pixels[y * width + x] = colorType switch
                {
                    0 => Sample(cur, x, bitDepth) / (float)maxValue,
                    3 => PaletteLuma(palette, Sample(cur, x, bitDepth)),
                    4 => cur[2 * x] / 255f,
                    2 => GrayImage.Luma(cur[3 * x], cur[3 * x + 1], cur[3 * x + 2]),
                    _ => GrayImage.Luma(cur[4 * x], cur[4 * x + 1], cur[4 * x + 2]),
                };
            }
            (prev, cur) = (cur, prev);
        }
        return new GrayImage(width, height, pixels);
    }

    private static int Sample(byte[] row, int x, int bitDepth)
    {
        int perByte = 8 / bitDepth;
        int shift = 8 - bitDepth * (x % perByte + 1);
        return (row[x / perByte] >> shift) & ((1 << bitDepth) - 1);
    }

    private static float PaletteLuma(byte[] palette, int index) =>
        3 * index + 2 < palette.Length
            ? GrayImage.Luma(palette[3 * index], palette[3 * index + 1], palette[3 * index + 2])
            : throw new InvalidDataException($"Palette index {index} is out of range.");

    private static void Unfilter(byte filter, ReadOnlySpan<byte> src, byte[] cur, byte[] prev, int bpp)
    {
        for (int i = 0; i < src.Length; i++)
        {
            int a = i >= bpp ? cur[i - bpp] : 0;
            int b = prev[i];
            int c = i >= bpp ? prev[i - bpp] : 0;
            int predictor = filter switch
            {
                0 => 0,
                1 => a,
                2 => b,
                3 => (a + b) / 2,
                4 => Paeth(a, b, c),
                _ => throw new InvalidDataException($"Unknown PNG filter {filter}."),
            };
            cur[i] = (byte)(src[i] + predictor);
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
