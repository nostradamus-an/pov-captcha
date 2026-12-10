namespace StereoCaptcha.Glyphs;

/// <summary>One character placed on the image, its strokes in pixel coordinates.</summary>
public sealed record PlacedGlyph(char Character, IReadOnlyList<Polyline> Strokes);

/// <summary>The laid-out answer and the stroke thickness to draw it with.</summary>
public sealed record GlyphLayoutResult(IReadOnlyList<PlacedGlyph> Glyphs, double StrokeRadius);

/// <summary>
/// Places the answer's glyphs on the image and distorts them: grid points are jittered,
/// each glyph is scaled, rotated by up to ±15° and shifted vertically, and neighbours sit
/// close enough to touch slightly.
/// </summary>
public static class GlyphLayout
{
    /// <summary>Largest rotation of a glyph, in degrees.</summary>
    public const double MaxRotationDegrees = 15;

    /// <summary>Largest jitter of a grid point, in grid units.</summary>
    public const double MaxJitter = 0.25;

    /// <summary>
    /// Lays out <paramref name="text"/> between <paramref name="marginX"/> and
    /// <c>width - marginX</c>, shrinking it if it does not fit.
    /// </summary>
    public static GlyphLayoutResult Layout(string text, int width, int height, int marginX, Prng rng)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        ArgumentNullException.ThrowIfNull(rng);

        int n = text.Length;
        double strokeRadius = height * 0.045;
        double unit = height * 0.62 / StrokeFont.CellHeight; // pixels per grid unit
        double glyphWidth = unit * StrokeFont.CellWidth;

        var gaps = new double[Math.Max(0, n - 1)];
        for (int i = 0; i < gaps.Length; i++)
        {
            gaps[i] = rng.NextDouble(0.08, 0.25) * glyphWidth;
        }

        double total = n * glyphWidth + gaps.Sum() + 2 * strokeRadius;
        double available = width - 2.0 * marginX;
        double fit = Math.Min(1.0, available / total);
        unit *= fit;
        glyphWidth *= fit;
        strokeRadius *= fit;
        for (int i = 0; i < gaps.Length; i++)
        {
            gaps[i] *= fit;
        }

        double slack = Math.Max(0, available - total * fit);
        double x = marginX + strokeRadius + rng.NextDouble(0, slack);

        var glyphs = new PlacedGlyph[n];
        for (int i = 0; i < n; i++)
        {
            double centerX = x + glyphWidth / 2;
            double centerY = height / 2.0 + rng.NextDouble(-0.05, 0.05) * height;
            glyphs[i] = PlaceGlyph(text[i], centerX, centerY, unit, height, strokeRadius, rng);
            if (i < gaps.Length)
            {
                x += glyphWidth + gaps[i];
            }
        }

        return new GlyphLayoutResult(glyphs, strokeRadius);
    }

    private static PlacedGlyph PlaceGlyph(
        char c, double centerX, double centerY, double unit, int height, double strokeRadius, Prng rng)
    {
        double scale = rng.NextDouble(0.92, 1.05) * unit;
        double angle = rng.NextDouble(-MaxRotationDegrees, MaxRotationDegrees) * Math.PI / 180;
        double cos = Math.Cos(angle), sin = Math.Sin(angle);

        // One offset per distinct grid point, so strokes that meet keep meeting.
        var jitter = new Dictionary<Vec2, Vec2>();
        var strokes = new List<Polyline>();
        foreach (Polyline stroke in StrokeFont.Get(c))
        {
            var points = new Vec2[stroke.Points.Count];
            for (int p = 0; p < points.Length; p++)
            {
                Vec2 g = stroke.Points[p];
                if (!jitter.TryGetValue(g, out Vec2 j))
                {
                    j = new Vec2(rng.NextDouble(-MaxJitter, MaxJitter), rng.NextDouble(-MaxJitter, MaxJitter));
                    jitter[g] = j;
                }
                double lx = (g.X + j.X - StrokeFont.CellWidth / 2) * scale;
                double ly = (g.Y + j.Y - StrokeFont.CellHeight / 2) * scale;
                points[p] = new Vec2(centerX + lx * cos - ly * sin, centerY + lx * sin + ly * cos);
            }
            strokes.Add(new Polyline(points));
        }

        // Keep the rotated glyph inside the image vertically.
        double minY = strokes.SelectMany(s => s.Points).Min(p => p.Y) - strokeRadius;
        double maxY = strokes.SelectMany(s => s.Points).Max(p => p.Y) + strokeRadius;
        double shift = minY < 1 ? 1 - minY : maxY > height - 1 ? height - 1 - maxY : 0;
        if (shift != 0)
        {
            strokes = strokes
                .Select(s => new Polyline(s.Points.Select(p => p with { Y = p.Y + shift }).ToArray()))
                .ToList();
        }

        return new PlacedGlyph(c, strokes);
    }
}
