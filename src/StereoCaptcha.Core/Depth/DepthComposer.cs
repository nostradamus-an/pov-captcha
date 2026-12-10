using StereoCaptcha.Glyphs;

namespace StereoCaptcha.Depth;

/// <summary>The target depth map together with the mask of pixels that belong to glyphs.</summary>
/// <param name="Depth">Background, glyphs and decoys.</param>
/// <param name="GlyphMask">True where a pixel belongs to a character stroke (decoys excluded).</param>
public sealed record ComposedDepth(DepthMap Depth, bool[] GlyphMask);

/// <summary>
/// Builds the target depth map: a wavy background, thick glyph strokes raised to
/// <see cref="CharacterLevel"/>, and a few decoy blobs at the same height, so that
/// "everything that sticks out" is not the same as "the answer".
/// </summary>
public static class DepthComposer
{
    /// <summary>Depth of glyph strokes and decoys.</summary>
    public const float CharacterLevel = 0.9f;

    /// <summary>Highest depth the background reaches.</summary>
    public const float BackgroundMax = 0.3f;

    /// <summary>Composes the depth map for already laid-out glyphs.</summary>
    /// <param name="layout">Glyphs in pixel coordinates.</param>
    /// <param name="width">Image width.</param>
    /// <param name="height">Image height.</param>
    /// <param name="marginX">Decoys are kept this far from the left and right edges.</param>
    /// <param name="rng">Source of randomness for the background and decoys.</param>
    public static ComposedDepth Compose(GlyphLayoutResult layout, int width, int height, int marginX, Prng rng)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(rng);

        var depth = new DepthMap(width, height);
        FillBackground(depth, rng);

        var glyphMask = new bool[width * height];
        foreach (PlacedGlyph glyph in layout.Glyphs)
        {
            foreach (Polyline stroke in glyph.Strokes)
            {
                Raster.StrokePolyline(glyphMask, width, height, stroke, layout.StrokeRadius);
            }
        }

        var decoyMask = new bool[width * height];
        AddDecoys(decoyMask, glyphMask, width, height, marginX, layout.StrokeRadius, rng);

        Span<float> values = depth.Values;
        for (int i = 0; i < values.Length; i++)
        {
            if (glyphMask[i] || decoyMask[i])
            {
                values[i] = CharacterLevel;
            }
        }

        return new ComposedDepth(depth, glyphMask);
    }

    private static void FillBackground(DepthMap depth, Prng rng)
    {
        // Two slow waves with random wavelength, direction and phase.
        double l1 = rng.NextDouble(140, 300), p1 = rng.NextDouble();
        double l2 = rng.NextDouble(90, 200), p2 = rng.NextDouble();
        double tilt = rng.NextDouble(-0.6, 0.6);
        for (int y = 0; y < depth.Height; y++)
        {
            for (int x = 0; x < depth.Width; x++)
            {
                double z = 0.15
                    + 0.08 * Math.Sin(2 * Math.PI * (x / l1 + p1))
                    + 0.06 * Math.Sin(2 * Math.PI * ((y + tilt * x) / l2 + p2));
                depth[x, y] = (float)Math.Clamp(z, 0, BackgroundMax);
            }
        }
    }

    private static void AddDecoys(
        bool[] decoyMask, bool[] glyphMask, int width, int height, int marginX, double strokeRadius, Prng rng)
    {
        int count = rng.Next(3, 7);
        int keepAway = (int)Math.Ceiling(strokeRadius * 0.6);
        var blob = new bool[width * height];
        for (int d = 0; d < count; d++)
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                double rx = rng.NextDouble(0.7, 1.6) * strokeRadius;
                double ry = rng.NextDouble(0.6, 1.4) * strokeRadius;
                double angle = rng.NextDouble(0, Math.PI);
                double cx = rng.NextDouble(marginX + rx, width - marginX - rx);
                double cy = rng.NextDouble(ry + 2, height - ry - 2);

                Array.Clear(blob);
                Raster.FillEllipse(blob, width, height, cx, cy, rx, ry, angle);
                if (!Raster.TouchesWithin(blob, glyphMask, width, height, keepAway))
                {
                    for (int i = 0; i < blob.Length; i++)
                    {
                        decoyMask[i] |= blob[i];
                    }
                    break;
                }
            }
        }
    }
}
