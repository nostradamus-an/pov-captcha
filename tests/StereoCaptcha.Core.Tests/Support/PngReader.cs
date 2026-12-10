using System.Buffers.Binary;
using System.IO.Compression;

namespace StereoCaptcha.Tests.Support;

/// <summary>
/// Independent PNG decoder for the subset PngWriter produces (indexed or 8-bit grey, filter 0,
/// no interlace). It checks the signature and every chunk CRC.
/// </summary>
internal sealed record DecodedPng(int Width, int Height, int BitDepth, int ColorType, byte[] Palette, byte[] Pixels)
{
    public static DecodedPng Decode(byte[] png)
    {
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Assert.Equal(signature, png[..8]);

        int pos = 8, width = 0, height = 0, bitDepth = 0, colorType = 0;
        byte[] palette = [];
        using var idat = new MemoryStream();
        bool ended = false;
        while (!ended)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            string type = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            byte[] data = png.AsSpan(pos + 8, length).ToArray();
            uint crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(pos + 8 + length));
            Assert.Equal(ReferenceCrc(png.AsSpan(pos + 4, 4 + length)), crc);
            pos += 12 + length;

            switch (type)
            {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(data);
                    height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(4));
                    bitDepth = data[8];
                    colorType = data[9];
                    Assert.Equal(0, data[12]);
                    break;
                case "PLTE":
                    palette = data;
                    break;
                case "IDAT":
                    idat.Write(data);
                    break;
                case "IEND":
                    ended = true;
                    break;
            }
        }
        Assert.Equal(png.Length, pos);

        idat.Position = 0;
        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress))
        {
            zlib.CopyTo(inflated);
        }
        byte[] raw = inflated.ToArray();

        int perByte = 8 / bitDepth;
        int rowBytes = (width + perByte - 1) / perByte;
        Assert.Equal(height * (rowBytes + 1), raw.Length);
        var pixels = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            int row = y * (rowBytes + 1);
            Assert.Equal(0, raw[row]); // filter type
            for (int x = 0; x < width; x++)
            {
                int shift = 8 - bitDepth * (x % perByte + 1);
                pixels[y * width + x] = (byte)((raw[row + 1 + x / perByte] >> shift) & ((1 << bitDepth) - 1));
            }
        }
        return new DecodedPng(width, height, bitDepth, colorType, palette, pixels);
    }

    // Bit-by-bit CRC-32, deliberately different from the table-driven one under test.
    private static uint ReferenceCrc(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }
        return ~crc;
    }
}
