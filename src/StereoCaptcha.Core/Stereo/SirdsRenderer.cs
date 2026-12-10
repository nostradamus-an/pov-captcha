using StereoCaptcha.Depth;

namespace StereoCaptcha.Stereo;

/// <summary>
/// Viewing geometry of a stereogram (Thimbleby, Inglis &amp; Witten, 1994).
/// </summary>
/// <param name="EyeSeparation">Distance between the eyes in screen pixels (E). The pattern period
/// runs from <c>E/2</c> at the far plane to <c>(1-μ)E/(2-μ)</c> at the near plane: 120…96 px for E = 240.</param>
/// <param name="DepthOfField">μ: how far in front of the far plane the near plane is, as a fraction
/// of the viewing distance. The classic value is 1/3.</param>
public sealed record SirdsParameters(int EyeSeparation = 240, double DepthOfField = 1.0 / 3)
{
    /// <summary>Pattern period (distance between linked pixels) for depth <paramref name="z"/>.</summary>
    public int Separation(double z) =>
        (int)Math.Round((1 - DepthOfField * z) * EyeSeparation / (2 - DepthOfField * z));

    /// <summary>Largest period, at the far plane.</summary>
    public int MaxSeparation => Separation(0);

    /// <summary>Smallest period, at the near plane.</summary>
    public int MinSeparation => Separation(1);
}

/// <summary>
/// Renders a single-image random-dot stereogram (SIRDS) with hidden-surface removal.
/// Output pixels are palette indices.
/// </summary>
public static class SirdsRenderer
{
    /// <summary>
    /// Renders <paramref name="depth"/> into palette indices in [0, <paramref name="paletteSize"/>).
    /// </summary>
    public static byte[] Render(DepthMap depth, SirdsParameters parameters, int paletteSize, Prng rng)
    {
        ArgumentNullException.ThrowIfNull(depth);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfLessThan(paletteSize, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(paletteSize, 256);

        int width = depth.Width, height = depth.Height;
        double mu = parameters.DepthOfField;
        double e = parameters.EyeSeparation;
        ReadOnlySpan<float> z = depth.Values;
        var pixels = new byte[width * height];
        var same = new int[width];

        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                same[x] = x;
            }

            for (int x = 0; x < width; x++)
            {
                double zx = z[row + x];
                int s = parameters.Separation(zx);
                // Alternate the rounding of odd separations between rows to avoid a bias.
                int left = x - (s + (s & y & 1)) / 2;
                int right = left + s;
                if (left < 0 || right >= width)
                {
                    continue;
                }

                // Hidden-surface removal: a point is drawn only if both eyes can see it,
                // i.e. no nearer surface crosses either line of sight.
                bool visible;
                double zt;
                int t = 1;
                do
                {
                    zt = zx + 2 * (2 - mu * zx) * t / (mu * e);
                    visible = (x - t < 0 || z[row + x - t] < zt) && (x + t >= width || z[row + x + t] < zt);
                    t++;
                }
                while (visible && zt < 1);

                if (!visible)
                {
                    continue;
                }

                // Record that pixels `left` and `right` must share a colour, keeping
                // the constraints as a chain of links that always point to the right.
                int k = same[left];
                while (k != left && k != right)
                {
                    if (k < right)
                    {
                        left = k;
                    }
                    else
                    {
                        left = right;
                        right = k;
                    }
                    k = same[left];
                }
                same[left] = right;
            }

            for (int x = width - 1; x >= 0; x--)
            {
                pixels[row + x] = same[x] == x
                    ? (byte)rng.Next(paletteSize)
                    : pixels[row + same[x]];
            }
        }

        return pixels;
    }
}
