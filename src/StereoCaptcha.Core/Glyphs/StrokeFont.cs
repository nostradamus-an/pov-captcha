namespace StereoCaptcha.Glyphs;

/// <summary>A 2-D point or vector.</summary>
public readonly record struct Vec2(double X, double Y);

/// <summary>An open chain of line segments.</summary>
public sealed record Polyline(IReadOnlyList<Vec2> Points);

/// <summary>
/// The project's own stroke font: every glyph is a few polylines on a
/// <see cref="CellWidth"/> × <see cref="CellHeight"/> grid, y pointing down.
/// Shapes are angular on purpose: they stay readable after jitter and rotation, and each
/// stroke is a separate unit that later frame-splitting modes can show or hide.
/// </summary>
public static class StrokeFont
{
    /// <summary>Width of the design grid.</summary>
    public const double CellWidth = 4;

    /// <summary>Height of the design grid.</summary>
    public const double CellHeight = 6;

    // Each stroke is a flat list of coordinates: x0, y0, x1, y1, ...
    private static readonly Dictionary<char, double[][]> Strokes = new()
    {
        ['3'] = [[0, 0, 4, 0, 4, 6, 0, 6], [1, 3, 4, 3]],
        ['4'] = [[3, 6, 3, 0, 0, 4, 4, 4]],
        ['6'] = [[3, 0, 0, 3, 0, 6, 4, 6, 4, 3, 0, 3]],
        ['7'] = [[0, 0, 4, 0, 1, 6]],
        ['9'] = [[4, 3, 0, 3, 0, 0, 4, 0, 4, 3, 1, 6]],
        ['A'] = [[0, 6, 2, 0, 4, 6], [1, 4, 3, 4]],
        ['C'] = [[4, 0, 0, 0, 0, 6, 4, 6]],
        ['D'] = [[0, 0, 0, 6, 2.5, 6, 4, 4.5, 4, 1.5, 2.5, 0, 0, 0]],
        ['E'] = [[4, 0, 0, 0, 0, 6, 4, 6], [0, 3, 3, 3]],
        ['F'] = [[4, 0, 0, 0, 0, 6], [0, 3, 3, 3]],
        ['G'] = [[4, 0, 0, 0, 0, 6, 4, 6, 4, 3, 2, 3]],
        ['H'] = [[0, 0, 0, 6], [4, 0, 4, 6], [0, 3, 4, 3]],
        ['J'] = [[4, 0, 4, 6, 0, 6, 0, 4]],
        ['K'] = [[0, 0, 0, 6], [4, 0, 0, 3, 4, 6]],
        ['M'] = [[0, 6, 0, 0, 2, 3, 4, 0, 4, 6]],
        ['N'] = [[0, 6, 0, 0, 4, 6, 4, 0]],
        ['P'] = [[0, 6, 0, 0, 4, 0, 4, 3, 0, 3]],
        ['R'] = [[0, 6, 0, 0, 4, 0, 4, 3, 0, 3, 4, 6]],
        ['T'] = [[0, 0, 4, 0], [2, 0, 2, 6]],
        ['U'] = [[0, 0, 0, 6, 4, 6, 4, 0]],
        ['V'] = [[0, 0, 2, 6, 4, 0]],
        ['W'] = [[0, 0, 1, 6, 2, 2, 3, 6, 4, 0]],
        ['X'] = [[0, 0, 4, 6], [4, 0, 0, 6]],
        ['Y'] = [[0, 0, 2, 3, 4, 0], [2, 3, 2, 6]],
    };

    /// <summary>Characters this font can draw.</summary>
    public static IEnumerable<char> SupportedCharacters => Strokes.Keys;

    /// <summary>Strokes of <paramref name="c"/> in grid coordinates.</summary>
    /// <exception cref="ArgumentException">The font has no glyph for <paramref name="c"/>.</exception>
    public static IReadOnlyList<Polyline> Get(char c)
    {
        if (!Strokes.TryGetValue(c, out double[][]? strokes))
        {
            throw new ArgumentException($"The stroke font has no glyph for '{c}'.", nameof(c));
        }

        var result = new Polyline[strokes.Length];
        for (int s = 0; s < strokes.Length; s++)
        {
            double[] flat = strokes[s];
            var points = new Vec2[flat.Length / 2];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new Vec2(flat[2 * i], flat[2 * i + 1]);
            }
            result[s] = new Polyline(points);
        }
        return result;
    }
}
