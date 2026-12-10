using StereoCaptcha.Glyphs;

namespace StereoCaptcha.Depth;

/// <summary>Minimal shape rasteriser into boolean masks; pixel (x, y) is sampled at its centre.</summary>
internal static class Raster
{
    /// <summary>Sets every pixel within <paramref name="radius"/> of the polyline.</summary>
    public static void StrokePolyline(bool[] mask, int width, int height, Polyline line, double radius)
    {
        IReadOnlyList<Vec2> p = line.Points;
        if (p.Count == 1)
        {
            StrokeSegment(mask, width, height, p[0], p[0], radius);
        }
        for (int i = 0; i + 1 < p.Count; i++)
        {
            StrokeSegment(mask, width, height, p[i], p[i + 1], radius);
        }
    }

    /// <summary>Sets every pixel within <paramref name="radius"/> of segment AB (round caps).</summary>
    public static void StrokeSegment(bool[] mask, int width, int height, Vec2 a, Vec2 b, double radius)
    {
        int x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.X, b.X) - radius));
        int x1 = Math.Min(width - 1, (int)Math.Ceiling(Math.Max(a.X, b.X) + radius));
        int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, b.Y) - radius));
        int y1 = Math.Min(height - 1, (int)Math.Ceiling(Math.Max(a.Y, b.Y) + radius));

        double dx = b.X - a.X, dy = b.Y - a.Y;
        double lengthSq = dx * dx + dy * dy;
        double r2 = radius * radius;

        for (int y = y0; y <= y1; y++)
        {
            double py = y + 0.5;
            for (int x = x0; x <= x1; x++)
            {
                double px = x + 0.5;
                double t = lengthSq == 0 ? 0 : Math.Clamp(((px - a.X) * dx + (py - a.Y) * dy) / lengthSq, 0, 1);
                double ex = px - (a.X + t * dx), ey = py - (a.Y + t * dy);
                if (ex * ex + ey * ey <= r2)
                {
                    mask[y * width + x] = true;
                }
            }
        }
    }

    /// <summary>Fills an ellipse with radii <paramref name="rx"/>, <paramref name="ry"/> rotated by <paramref name="angle"/>.</summary>
    public static void FillEllipse(bool[] mask, int width, int height, double cx, double cy, double rx, double ry, double angle)
    {
        double r = Math.Max(rx, ry);
        int x0 = Math.Max(0, (int)Math.Floor(cx - r)), x1 = Math.Min(width - 1, (int)Math.Ceiling(cx + r));
        int y0 = Math.Max(0, (int)Math.Floor(cy - r)), y1 = Math.Min(height - 1, (int)Math.Ceiling(cy + r));
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                double u = (dx * cos + dy * sin) / rx;
                double v = (-dx * sin + dy * cos) / ry;
                if (u * u + v * v <= 1)
                {
                    mask[y * width + x] = true;
                }
            }
        }
    }

    /// <summary>Whether any set pixel of <paramref name="a"/> lies within <paramref name="distance"/> pixels (Chebyshev) of a set pixel of <paramref name="b"/>.</summary>
    public static bool TouchesWithin(bool[] a, bool[] b, int width, int height, int distance)
    {
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (!a[y * width + x])
                {
                    continue;
                }
                for (int yy = Math.Max(0, y - distance); yy <= Math.Min(height - 1, y + distance); yy++)
                {
                    for (int xx = Math.Max(0, x - distance); xx <= Math.Min(width - 1, x + distance); xx++)
                    {
                        if (b[yy * width + xx])
                        {
                            return true;
                        }
                    }
                }
            }
        }
        return false;
    }
}
