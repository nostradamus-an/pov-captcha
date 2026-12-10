using StereoCaptcha.Solver.Imaging;

namespace StereoCaptcha.Solver;

/// <summary>
/// Per-pixel pattern period recovered from frames. A smaller separation means a nearer surface.
/// </summary>
public sealed class DisparityMap
{
    internal DisparityMap(int width, int height, int[] separation, int period, int minSeparation, int maxSeparation, int validLeft, int validRight)
    {
        Width = width;
        Height = height;
        Separation = separation;
        Period = period;
        MinSeparation = minSeparation;
        MaxSeparation = maxSeparation;
        ValidLeft = validLeft;
        ValidRight = validRight;
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>Best-matching separation per pixel, row-major.</summary>
    public int[] Separation { get; }

    /// <summary>Dominant period of the whole image (the background's).</summary>
    public int Period { get; }

    /// <summary>Smallest separation searched.</summary>
    public int MinSeparation { get; }

    /// <summary>Largest separation searched.</summary>
    public int MaxSeparation { get; }

    /// <summary>First column where depth can be decoded (half a period from the edge).</summary>
    public int ValidLeft { get; }

    /// <summary>Last column where depth can be decoded.</summary>
    public int ValidRight { get; }

    /// <summary>Near = white, for looking at what the attacker "saw".</summary>
    public byte[] ToGrayscale()
    {
        var gray = new byte[Separation.Length];
        float range = Math.Max(1, MaxSeparation - MinSeparation);
        for (int y = 0; y < Height; y++)
        {
            for (int x = ValidLeft; x <= ValidRight; x++)
            {
                int i = y * Width + x;
                if (Separation[i] == DisparityDecoder.Undecided)
                {
                    continue;
                }
                gray[i] = (byte)Math.Clamp((MaxSeparation - Separation[i]) / range * 255f, 0, 255);
            }
        }
        return gray;
    }
}

/// <summary>
/// The textbook autostereogram attack, no AI involved: for every pixel find the horizontal shift
/// at which the dot pattern repeats. Several frames are fused by summing their matching costs, so
/// evidence from every frame counts at once.
/// </summary>
public static class DisparityDecoder
{
    /// <summary>Separation value of pixels with no convincing match.</summary>
    public const int Undecided = -1;

    /// <summary>
    /// Finds which shifts the image uses at all, without knowing the generator's settings: every
    /// shift whose mean brightness difference is clearly below the typical (non-repeating) level.
    /// </summary>
    /// <returns>The strongest shift, and the smallest and largest repeating shifts.</returns>
    public static (int Period, int Min, int Max) EstimateSeparationRange(IReadOnlyList<GrayImage> frames)
    {
        CheckFrames(frames);
        int w = frames[0].Width;
        const int first = 16;
        double[] costs = ShiftCosts(frames, first, w / 3);

        double[] sorted = costs.Order().ToArray();
        double baseline = sorted[sorted.Length / 2];
        double lowest = sorted[0];
        double threshold = baseline - 0.2 * (baseline - lowest);

        int period = first + Array.IndexOf(costs, lowest);
        int min = int.MaxValue, max = 0;
        for (int i = 0; i < costs.Length; i++)
        {
            if (costs[i] <= threshold)
            {
                min = Math.Min(min, first + i);
                max = Math.Max(max, first + i);
            }
        }
        return (period, Math.Max(first, min - 3), max + 3);
    }

    /// <summary>Mean absolute brightness difference between pixels <c>s</c> apart, for each s in range.</summary>
    private static double[] ShiftCosts(IReadOnlyList<GrayImage> frames, int from, int to)
    {
        int w = frames[0].Width, h = frames[0].Height;
        var costs = new double[to - from + 1];
        for (int s = from; s <= to; s++)
        {
            double cost = 0;
            foreach (GrayImage f in frames)
            {
                float[] p = f.Pixels;
                for (int y = 0; y < h; y += 2)
                {
                    int row = y * w;
                    for (int x = 0; x + s < w; x++)
                    {
                        cost += Math.Abs(p[row + x] - p[row + x + s]);
                    }
                }
            }
            costs[s - from] = cost / (w - s);
        }
        return costs;
    }

    /// <summary>Decodes the separation of every pixel from one or more frames of the same depth.</summary>
    /// <param name="frames">Frames to fuse; one frame is the single-screenshot attack.</param>
    /// <param name="halfWindowX">Half-width of the matching window.</param>
    /// <param name="halfWindowY">Half-height of the matching window.</param>
    /// <param name="medianRadius">Radius of the median filter applied to the result; 0 turns it off.</param>
    /// <param name="maxMismatch">A pixel whose best match is still worse than this fraction of the
    /// mismatch of unrelated pixels is left undecided (<see cref="Undecided"/>). Such pixels sit in
    /// occlusion shadows that only one eye sees; without this they borrow the depth of the stroke
    /// next to them and every glyph comes out fat.</param>
    public static DisparityMap Decode(
        IReadOnlyList<GrayImage> frames, int halfWindowX = 3, int halfWindowY = 2, int medianRadius = 1, double maxMismatch = 0.35)
    {
        CheckFrames(frames);
        int w = frames[0].Width, h = frames[0].Height, n = w * h;
        (int period, int minS, int maxS) = EstimateSeparationRange(frames);

        var bestCost = new float[n];
        Array.Fill(bestCost, float.MaxValue);
        var bestS = new int[n];
        var diff = new float[n];
        var tmp = new float[n];

        for (int s = minS; s <= maxS; s++)
        {
            int half = s / 2;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int left = x - half, right = left + s;
                    if (left < 0 || right >= w)
                    {
                        diff[row + x] = frames.Count; // as bad as a full mismatch in every frame
                        continue;
                    }
                    float d = 0;
                    foreach (GrayImage f in frames)
                    {
                        d += Math.Abs(f.Pixels[row + left] - f.Pixels[row + right]);
                    }
                    diff[row + x] = d;
                }
            }

            BoxFilter(diff, tmp, w, h, halfWindowX, halfWindowY);

            for (int i = 0; i < n; i++)
            {
                if (diff[i] < bestCost[i])
                {
                    bestCost[i] = diff[i];
                    bestS[i] = s;
                }
            }
        }

        // Mismatch level of unrelated pixels, measured at a shift no surface uses.
        double unrelated = 0;
        int probe = Math.Max(1, minS / 2);
        foreach (GrayImage f in frames)
        {
            double sum = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x + probe < w; x++)
                {
                    sum += Math.Abs(f.Pixels[y * w + x] - f.Pixels[y * w + x + probe]);
                }
            }
            unrelated += sum / (h * (w - probe));
        }
        float limit = (float)(maxMismatch * unrelated * (2 * halfWindowX + 1) * (2 * halfWindowY + 1));
        for (int i = 0; i < n; i++)
        {
            if (bestCost[i] > limit)
            {
                bestS[i] = Undecided;
            }
        }

        int[] smoothed = medianRadius > 0 ? Median(bestS, w, h, medianRadius) : bestS;
        int validLeft = maxS / 2 + halfWindowX;
        int validRight = w - 1 - maxS / 2 - halfWindowX;
        return new DisparityMap(w, h, smoothed, period, minS, maxS, validLeft, validRight);
    }

    private static void CheckFrames(IReadOnlyList<GrayImage> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count == 0)
        {
            throw new ArgumentException("At least one frame is required.", nameof(frames));
        }
        if (frames.Any(f => f.Width != frames[0].Width || f.Height != frames[0].Height))
        {
            throw new ArgumentException("All frames must have the same size.", nameof(frames));
        }
    }

    /// <summary>In-place box sum over a (2rx+1)×(2ry+1) window, clipped at the borders.</summary>
    private static void BoxFilter(float[] data, float[] tmp, int w, int h, int rx, int ry)
    {
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            float sum = 0;
            for (int x = 0; x <= Math.Min(rx, w - 1); x++)
            {
                sum += data[row + x];
            }
            for (int x = 0; x < w; x++)
            {
                tmp[row + x] = sum;
                int add = x + rx + 1, remove = x - rx;
                if (add < w)
                {
                    sum += data[row + add];
                }
                if (remove >= 0)
                {
                    sum -= data[row + remove];
                }
            }
        }
        for (int x = 0; x < w; x++)
        {
            float sum = 0;
            for (int y = 0; y <= Math.Min(ry, h - 1); y++)
            {
                sum += tmp[y * w + x];
            }
            for (int y = 0; y < h; y++)
            {
                data[y * w + x] = sum;
                int add = y + ry + 1, remove = y - ry;
                if (add < h)
                {
                    sum += tmp[add * w + x];
                }
                if (remove >= 0)
                {
                    sum -= tmp[remove * w + x];
                }
            }
        }
    }

    private static int[] Median(int[] values, int w, int h, int radius)
    {
        var result = new int[values.Length];
        Span<int> window = stackalloc int[(2 * radius + 1) * (2 * radius + 1)];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int count = 0;
                for (int yy = Math.Max(0, y - radius); yy <= Math.Min(h - 1, y + radius); yy++)
                {
                    for (int xx = Math.Max(0, x - radius); xx <= Math.Min(w - 1, x + radius); xx++)
                    {
                        int v = values[yy * w + xx];
                        if (v != Undecided)
                        {
                            window[count++] = v;
                        }
                    }
                }
                if (count == 0)
                {
                    result[y * w + x] = Undecided;
                    continue;
                }
                Span<int> filled = window[..count];
                filled.Sort();
                result[y * w + x] = filled[count / 2];
            }
        }
        return result;
    }
}
