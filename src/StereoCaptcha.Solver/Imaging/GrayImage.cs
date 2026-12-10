using StereoCaptcha.Stereo;

namespace StereoCaptcha.Solver.Imaging;

/// <summary>A frame as the attacker sees it: brightness per pixel, row by row.</summary>
public sealed class GrayImage
{
    /// <summary>Wraps <paramref name="pixels"/> (row-major, <c>width * height</c> values).</summary>
    public GrayImage(int width, int height, float[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.Length != width * height)
        {
            throw new ArgumentException($"Expected {width * height} pixels, got {pixels.Length}.", nameof(pixels));
        }
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>Brightness values, <c>y * Width + x</c>.</summary>
    public float[] Pixels { get; }

    /// <summary>The brightness the browser would show for a generated frame.</summary>
    public static GrayImage FromFrame(Frame frame, Palette palette)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(palette);
        ReadOnlySpan<byte> rgb = palette.Rgb;
        var levels = new float[palette.Count];
        for (int i = 0; i < levels.Length; i++)
        {
            levels[i] = Luma(rgb[3 * i], rgb[3 * i + 1], rgb[3 * i + 2]);
        }
        var pixels = new float[frame.Pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = levels[frame.Pixels[i]];
        }
        return new GrayImage(frame.Width, frame.Height, pixels);
    }

    /// <summary>Pixel-wise mean of equally sized images: the "average the frames" attack.</summary>
    public static GrayImage Average(IReadOnlyList<GrayImage> images)
    {
        ArgumentNullException.ThrowIfNull(images);
        if (images.Count == 0)
        {
            throw new ArgumentException("At least one image is required.", nameof(images));
        }
        int w = images[0].Width, h = images[0].Height;
        var sum = new float[w * h];
        foreach (GrayImage img in images)
        {
            for (int i = 0; i < sum.Length; i++)
            {
                sum[i] += img.Pixels[i];
            }
        }
        for (int i = 0; i < sum.Length; i++)
        {
            sum[i] /= images.Count;
        }
        return new GrayImage(w, h, sum);
    }

    internal static float Luma(byte r, byte g, byte b) => (0.299f * r + 0.587f * g + 0.114f * b) / 255f;
}
