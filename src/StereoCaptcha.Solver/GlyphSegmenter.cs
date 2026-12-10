namespace StereoCaptcha.Solver;

/// <summary>
/// Turns a disparity map into a clean mask of raised strokes and cuts it into character columns.
/// </summary>
internal static class GlyphSegmenter
{
    /// <summary>
    /// Raised pixels: separation below an Otsu threshold, cleaned by opening and closing, with
    /// small blobs removed. Removing blobs defeats the generator's decoys, which are deliberately
    /// smaller than any glyph.
    /// </summary>
    public static bool[] RaisedMask(DisparityMap map)
    {
        int w = map.Width, h = map.Height;
        var values = new List<int>(w * h);
        for (int y = 0; y < h; y++)
        {
            for (int x = map.ValidLeft; x <= map.ValidRight; x++)
            {
                int v = map.Separation[y * w + x];
                if (v != DisparityDecoder.Undecided)
                {
                    values.Add(v);
                }
            }
        }
        int threshold = Otsu(values, map.MinSeparation, map.MaxSeparation);

        var mask = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = map.ValidLeft; x <= map.ValidRight; x++)
            {
                int i = y * w + x;
                mask[i] = map.Separation[i] != DisparityDecoder.Undecided && map.Separation[i] <= threshold;
            }
        }

        // Glyphs cover a minority of the image. A mask covering most of it means the depth has no
        // two levels to tell apart (a flat or non-stereo image), not that everything is a glyph.
        int raised = mask.Count(m => m);
        if (raised > 0.6 * values.Count)
        {
            return new bool[w * h];
        }

        mask = Dilate(Erode(mask, w, h), w, h); // open: drop speckles
        mask = Erode(Dilate(mask, w, h), w, h); // close: fill pinholes

        double scale = h / 160.0;
        RemoveSmallComponents(mask, w, h, minArea: (int)(800 * scale * scale));
        return mask;
    }

    /// <summary>
    /// Possible cut columns: the left edge, every local minimum of the smoothed column projection,
    /// and the right edge (exclusive), in increasing order.
    /// </summary>
    public static int[] CutCandidates(bool[] mask, int w, int h, out int x0, out int x1)
    {
        double[] smooth = SmoothedProjection(mask, w, h, out x0, out x1);
        if (x0 < 0)
        {
            return [];
        }

        var cuts = new List<int> { x0 };
        const int radius = 4;
        for (int x = x0 + 1; x <= x1; x++)
        {
            bool isMinimum = true;
            for (int t = Math.Max(x0, x - radius); t <= Math.Min(x1, x + radius) && isMinimum; t++)
            {
                // Strict on the left, loose on the right: one candidate per flat valley.
                isMinimum = t < x ? smooth[t] > smooth[x] : smooth[t] >= smooth[x];
            }
            if (isMinimum)
            {
                cuts.Add(x);
            }
        }
        // A regular grid as well, for glyphs that overlap without any valley between them.
        for (int x = x0 + 6; x < x1; x += 6)
        {
            cuts.Add(x);
        }
        cuts.Add(x1 + 1);
        return cuts.Distinct().Order().ToArray();
    }

    private static double[] SmoothedProjection(bool[] mask, int w, int h, out int x0, out int x1)
    {
        var projection = new int[w];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (mask[y * w + x])
                {
                    projection[x]++;
                }
            }
        }
        x0 = Array.FindIndex(projection, v => v > 0);
        x1 = Array.FindLastIndex(projection, v => v > 0);
        var smooth = new double[w];
        for (int x = 0; x < w; x++)
        {
            int sum = 0, n = 0;
            for (int t = Math.Max(0, x - 2); t <= Math.Min(w - 1, x + 2); t++)
            {
                sum += projection[t];
                n++;
            }
            smooth[x] = (double)sum / n;
        }
        return smooth;
    }

    internal static int Otsu(IReadOnlyList<int> values, int min, int max)
    {
        var hist = new long[max - min + 1];
        foreach (int v in values)
        {
            hist[Math.Clamp(v, min, max) - min]++;
        }
        long total = values.Count;
        double sumAll = 0;
        for (int i = 0; i < hist.Length; i++)
        {
            sumAll += i * (double)hist[i];
        }

        double sumBelow = 0, bestVar = -1;
        long countBelow = 0;
        int best = 0;
        for (int t = 0; t < hist.Length; t++)
        {
            countBelow += hist[t];
            sumBelow += t * (double)hist[t];
            long countAbove = total - countBelow;
            if (countBelow == 0 || countAbove == 0)
            {
                continue;
            }
            double meanBelow = sumBelow / countBelow;
            double meanAbove = (sumAll - sumBelow) / countAbove;
            double between = (double)countBelow * countAbove * (meanBelow - meanAbove) * (meanBelow - meanAbove);
            if (between > bestVar)
            {
                bestVar = between;
                best = t;
            }
        }
        return min + best;
    }

    private static bool[] Erode(bool[] m, int w, int h) => Morph(m, w, h, erode: true);

    private static bool[] Dilate(bool[] m, int w, int h) => Morph(m, w, h, erode: false);

    private static bool[] Morph(bool[] m, int w, int h, bool erode)
    {
        var r = new bool[m.Length];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool acc = erode;
                for (int yy = y - 1; yy <= y + 1; yy++)
                {
                    for (int xx = x - 1; xx <= x + 1; xx++)
                    {
                        bool v = yy >= 0 && yy < h && xx >= 0 && xx < w && m[yy * w + xx];
                        acc = erode ? acc && v : acc || v;
                    }
                }
                r[y * w + x] = acc;
            }
        }
        return r;
    }

    internal static void RemoveSmallComponents(bool[] mask, int w, int h, int minArea)
    {
        var seen = new bool[mask.Length];
        var stack = new Stack<int>();
        var component = new List<int>();
        for (int start = 0; start < mask.Length; start++)
        {
            if (!mask[start] || seen[start])
            {
                continue;
            }
            component.Clear();
            stack.Push(start);
            seen[start] = true;
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                component.Add(i);
                int x = i % w, y = i / w;
                for (int yy = y - 1; yy <= y + 1; yy++)
                {
                    for (int xx = x - 1; xx <= x + 1; xx++)
                    {
                        if (yy < 0 || yy >= h || xx < 0 || xx >= w)
                        {
                            continue;
                        }
                        int j = yy * w + xx;
                        if (mask[j] && !seen[j])
                        {
                            seen[j] = true;
                            stack.Push(j);
                        }
                    }
                }
            }
            if (component.Count < minArea)
            {
                foreach (int i in component)
                {
                    mask[i] = false;
                }
            }
        }
    }
}
