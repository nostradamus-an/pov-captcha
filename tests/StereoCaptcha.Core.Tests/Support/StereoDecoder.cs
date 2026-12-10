using StereoCaptcha.Stereo;

namespace StereoCaptcha.Tests.Support;

/// <summary>
/// The textbook attack from the threat model, kept tiny: for every pixel find the shift at which
/// the dot pattern repeats. It only checks that the renderer really encodes depth;
/// the real attacker lives in StereoCaptcha.Solver (stage 2).
/// </summary>
internal static class StereoDecoder
{
    /// <summary>Per-pixel best-matching separation (0 where undecidable).</summary>
    public static int[] DecodeSeparations(byte[] pixels, int width, int height, SirdsParameters p, int window = 3)
    {
        int sMin = p.MinSeparation - 2, sMax = p.MaxSeparation + 2;
        var result = new int[width * height];
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                int best = 0, bestCost = int.MaxValue;
                for (int s = sMin; s <= sMax; s++)
                {
                    int left = x - s / 2;
                    if (left - window < 0 || left + s + window >= width)
                    {
                        continue;
                    }
                    int cost = 0;
                    for (int i = -window; i <= window; i++)
                    {
                        if (pixels[row + left + i] != pixels[row + left + s + i])
                        {
                            cost++;
                        }
                    }
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        best = s;
                    }
                }
                result[row + x] = best;
            }
        }
        return result;
    }
}
