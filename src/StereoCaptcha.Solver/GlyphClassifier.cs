using StereoCaptcha.Glyphs;
using StereoCaptcha.Text;

namespace StereoCaptcha.Solver;

/// <summary>
/// Font-aware OCR: nearest neighbour over glyphs rendered with the generator's own font and
/// distortions. The project is open source, so a targeted attacker knows both; a generic OCR
/// would understate how readable the glyphs are to a machine.
/// </summary>
public sealed class GlyphClassifier
{
    internal const int FeatureWidth = 20;
    internal const int FeatureHeight = 28;

    private static readonly Lazy<GlyphClassifier> DefaultInstance = new(() => new GlyphClassifier(variantsPerCharacter: 60, seed: 20261210));

    private readonly List<(char Character, float[] Feature)> _templates = [];

    /// <summary>Renders <paramref name="variantsPerCharacter"/> distorted samples of every alphabet character.</summary>
    public GlyphClassifier(int variantsPerCharacter, ulong seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(variantsPerCharacter);
        const int w = 200, h = 160;
        var rng = new Prng(seed);
        var mask = new bool[w * h];
        foreach (char c in Alphabet.Characters)
        {
            for (int v = 0; v < variantsPerCharacter; v++)
            {
                Array.Clear(mask);
                GlyphLayoutResult layout = GlyphLayout.Layout(c.ToString(), w, h, 10, rng);
                // Decoded strokes come out fatter than drawn ones (matching window, median filter).
                double radius = layout.StrokeRadius * rng.NextDouble(1.0, 1.6);
                foreach (Polyline stroke in layout.Glyphs[0].Strokes)
                {
                    for (int i = 0; i + 1 < stroke.Points.Count; i++)
                    {
                        StrokeSegment(mask, w, h, stroke.Points[i], stroke.Points[i + 1], radius);
                    }
                }
                float[]? feature = Feature(mask, w, h, 0, w);
                if (feature is not null)
                {
                    _templates.Add((c, feature));
                }
            }
        }
    }

    /// <summary>Shared instance with 60 variants per character.</summary>
    public static GlyphClassifier Default => DefaultInstance.Value;

    /// <summary>
    /// Classifies the set pixels of <paramref name="mask"/> in columns
    /// [<paramref name="x0"/>, <paramref name="x1"/>). Returns '?' when the range is empty.
    /// </summary>
    public (char Character, float Distance) Classify(bool[] mask, int width, int height, int x0, int x1)
    {
        float[]? feature = Feature(mask, width, height, x0, x1);
        if (feature is null)
        {
            return ('?', float.MaxValue);
        }

        char best = '?';
        float bestDistance = float.MaxValue;
        foreach ((char c, float[] t) in _templates)
        {
            float d = 0;
            for (int i = 0; i < t.Length && d < bestDistance; i++)
            {
                float e = feature[i] - t[i];
                d += e * e;
            }
            if (d < bestDistance)
            {
                bestDistance = d;
                best = c;
            }
        }
        return (best, bestDistance);
    }

    /// <summary>
    /// Bounding box of the set pixels, scaled to fit <see cref="FeatureWidth"/>×<see cref="FeatureHeight"/>
    /// keeping the aspect ratio, blurred and normalised to unit length.
    /// </summary>
    internal static float[]? Feature(bool[] mask, int width, int height, int x0, int x1)
    {
        int bx0 = int.MaxValue, bx1 = -1, by0 = int.MaxValue, by1 = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                if (mask[y * width + x])
                {
                    bx0 = Math.Min(bx0, x);
                    bx1 = Math.Max(bx1, x);
                    by0 = Math.Min(by0, y);
                    by1 = Math.Max(by1, y);
                }
            }
        }
        if (bx1 < 0)
        {
            return null;
        }

        int bw = bx1 - bx0 + 1, bh = by1 - by0 + 1;
        float scale = Math.Min((FeatureWidth - 2f) / bw, (FeatureHeight - 2f) / bh);
        float offX = (FeatureWidth - bw * scale) / 2, offY = (FeatureHeight - bh * scale) / 2;

        var cells = new float[FeatureWidth * FeatureHeight];
        for (int y = by0; y <= by1; y++)
        {
            for (int x = bx0; x <= bx1; x++)
            {
                if (mask[y * width + x])
                {
                    int fx = Math.Clamp((int)((x - bx0 + 0.5f) * scale + offX), 0, FeatureWidth - 1);
                    int fy = Math.Clamp((int)((y - by0 + 0.5f) * scale + offY), 0, FeatureHeight - 1);
                    cells[fy * FeatureWidth + fx] += 1;
                }
            }
        }

        var blurred = new float[cells.Length];
        double norm = 0;
        for (int y = 0; y < FeatureHeight; y++)
        {
            for (int x = 0; x < FeatureWidth; x++)
            {
                float sum = 0;
                for (int yy = Math.Max(0, y - 1); yy <= Math.Min(FeatureHeight - 1, y + 1); yy++)
                {
                    for (int xx = Math.Max(0, x - 1); xx <= Math.Min(FeatureWidth - 1, x + 1); xx++)
                    {
                        sum += cells[yy * FeatureWidth + xx];
                    }
                }
                blurred[y * FeatureWidth + x] = sum;
                norm += sum * sum;
            }
        }
        float inv = norm > 0 ? (float)(1 / Math.Sqrt(norm)) : 0;
        for (int i = 0; i < blurred.Length; i++)
        {
            blurred[i] *= inv;
        }
        return blurred;
    }

    private static void StrokeSegment(bool[] mask, int width, int height, Vec2 a, Vec2 b, double radius)
    {
        int x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.X, b.X) - radius));
        int x1 = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(a.X, b.X) + radius));
        int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, b.Y) - radius));
        int y1 = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(a.Y, b.Y) + radius));
        double dx = b.X - a.X, dy = b.Y - a.Y, lengthSq = dx * dx + dy * dy, r2 = radius * radius;
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                double px = x + 0.5, py = y + 0.5;
                double t = lengthSq == 0 ? 0 : Math.Clamp(((px - a.X) * dx + (py - a.Y) * dy) / lengthSq, 0, 1);
                double ex = px - (a.X + t * dx), ey = py - (a.Y + t * dy);
                if (ex * ex + ey * ey <= r2)
                {
                    mask[y * width + x] = true;
                }
            }
        }
    }
}
