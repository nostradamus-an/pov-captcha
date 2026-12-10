using StereoCaptcha.Stereo;

namespace StereoCaptcha.Encoding;

/// <summary>Packs all frames into one PNG: frames stacked top to bottom, frame <c>i</c> at <c>y = i * height</c>.</summary>
public static class SpriteEncoder
{
    /// <summary>Encodes <paramref name="frames"/> (all the same size) as a vertical sprite.</summary>
    public static byte[] Encode(IReadOnlyList<Frame> frames, Palette palette)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(palette);
        if (frames.Count == 0)
        {
            throw new ArgumentException("At least one frame is required.", nameof(frames));
        }

        int width = frames[0].Width, height = frames[0].Height;
        var pixels = new byte[width * height * frames.Count];
        for (int i = 0; i < frames.Count; i++)
        {
            Frame f = frames[i];
            if (f.Width != width || f.Height != height)
            {
                throw new ArgumentException("All frames must have the same size.", nameof(frames));
            }
            f.Pixels.CopyTo(pixels.AsSpan(i * width * height));
        }
        return PngWriter.WriteIndexed(width, height * frames.Count, pixels, palette);
    }
}
