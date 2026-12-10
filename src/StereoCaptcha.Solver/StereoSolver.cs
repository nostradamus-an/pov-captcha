using StereoCaptcha.Solver.Imaging;

namespace StereoCaptcha.Solver;

/// <summary>Which frames the attacker uses and how it combines them.</summary>
public enum AttackStrategy
{
    /// <summary>One screenshot: the first frame only.</summary>
    OneFrame,

    /// <summary>The first three frames, decoded jointly.</summary>
    ThreeFrames,

    /// <summary>All frames averaged pixel by pixel, then decoded as one image.</summary>
    AllAveraged,

    /// <summary>All frames decoded jointly: matching costs of every frame are summed.</summary>
    AllFused,
}

/// <summary>What the attacker read and the intermediate images that led to it.</summary>
/// <param name="Guess">The recovered answer; '?' for characters it could not find.</param>
/// <param name="Disparity">Decoded depth.</param>
/// <param name="RaisedMask">Pixels judged to belong to glyphs.</param>
public sealed record SolveResult(string Guess, DisparityMap Disparity, bool[] RaisedMask);

/// <summary>
/// The reference attacker: disparity decoding → raised-stroke mask → column split → font-aware OCR.
/// </summary>
public sealed class StereoSolver
{
    private const double WidthPenalty = 0.3;

    private readonly int _answerLength;
    private readonly GlyphClassifier _classifier;

    /// <summary>Creates a solver for answers of <paramref name="answerLength"/> characters.</summary>
    public StereoSolver(int answerLength = 4, GlyphClassifier? classifier = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(answerLength);
        _answerLength = answerLength;
        _classifier = classifier ?? GlyphClassifier.Default;
    }

    /// <summary>Attacks <paramref name="frames"/> (in playback order) with <paramref name="strategy"/>.</summary>
    public SolveResult Solve(IReadOnlyList<GrayImage> frames, AttackStrategy strategy)
    {
        ArgumentNullException.ThrowIfNull(frames);
        IReadOnlyList<GrayImage> input = strategy switch
        {
            AttackStrategy.OneFrame => [frames[0]],
            AttackStrategy.ThreeFrames => frames.Take(3).ToArray(),
            AttackStrategy.AllAveraged => [GrayImage.Average(frames)],
            AttackStrategy.AllFused => frames,
            _ => throw new ArgumentOutOfRangeException(nameof(strategy)),
        };
        return SolveJointly(input);
    }

    /// <summary>Decodes <paramref name="images"/> jointly and reads the characters.</summary>
    public SolveResult SolveJointly(IReadOnlyList<GrayImage> images)
    {
        DisparityMap disparity = DisparityDecoder.Decode(images);
        int w = disparity.Width, h = disparity.Height;
        bool[] mask = GlyphSegmenter.RaisedMask(disparity);

        return new SolveResult(Read(mask, w, h), disparity, mask);
    }

    /// <summary>
    /// Chooses where to cut the mask into characters by trying the plausible cut positions
    /// (valleys of the column projection) and keeping the split whose pieces the classifier
    /// recognises best. Touching glyphs defeat a fixed split; this search does not need one.
    /// </summary>
    internal string Read(bool[] mask, int w, int h)
    {
        int n = _answerLength;
        int[] candidates = GlyphSegmenter.CutCandidates(mask, w, h, out int x0, out int x1);
        if (candidates.Length < 2)
        {
            return new string('?', n);
        }

        double expected = (x1 - x0 + 1) / (double)n;
        double minWidth = 0.45 * expected, maxWidth = 1.7 * expected;
        var cache = new Dictionary<(int, int), (char Character, float Distance)>();
        (char, float) Piece(int a, int b)
        {
            if (!cache.TryGetValue((a, b), out var r))
            {
                r = _classifier.Classify(mask, w, h, a, b);
                cache[(a, b)] = r;
            }
            return r;
        }

        // best[k, j]: lowest total distance for k pieces ending at candidates[j].
        int m = candidates.Length;
        var best = new float[n + 1, m];
        var from = new int[n + 1, m];
        for (int k = 0; k <= n; k++)
        {
            for (int j = 0; j < m; j++)
            {
                best[k, j] = float.MaxValue;
            }
        }
        best[0, 0] = 0; // candidates[0] is the left edge, candidates[^1] the right edge
        for (int k = 1; k <= n; k++)
        {
            for (int j = 1; j < m; j++)
            {
                for (int i = 0; i < j; i++)
                {
                    int width = candidates[j] - candidates[i];
                    if (best[k - 1, i] == float.MaxValue || width < minWidth || width > maxWidth)
                    {
                        continue;
                    }
                    // Glyphs have similar widths: a piece much wider or narrower than average
                    // usually holds parts of two glyphs or half of one.
                    double deviation = (width - expected) / expected;
                    float total = best[k - 1, i] + Piece(candidates[i], candidates[j]).Item2
                        + (float)(WidthPenalty * deviation * deviation);
                    if (total < best[k, j])
                    {
                        best[k, j] = total;
                        from[k, j] = i;
                    }
                }
            }
        }

        if (best[n, m - 1] == float.MaxValue)
        {
            return new string('?', n);
        }
        var guess = new char[n];
        for (int k = n, j = m - 1; k >= 1; k--)
        {
            int i = from[k, j];
            guess[k - 1] = Piece(candidates[i], candidates[j]).Item1;
            j = i;
        }
        return new string(guess);
    }
}
