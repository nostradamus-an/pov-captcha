using StereoCaptcha.Depth;

namespace StereoCaptcha.Temporal;

/// <summary>How the target depth is spread over the frames of an animation.</summary>
public enum SplitMode
{
    /// <summary>One stereogram with the full depth. Baseline: known to be machine-readable.</summary>
    Static,

    /// <summary>Fresh random dots in every frame, full depth in each. Baseline 2: every frame still holds the whole answer.</summary>
    DynamicDots,

    /// <summary>Each frame shows depth on only part of the glyphs; together the frames cover them. Main candidate (stage 3).</summary>
    SparseMask,

    /// <summary>Each frame is target + noise; the noise of all frames sums to zero (stage 3).</summary>
    NoiseCancel,

    /// <summary>Parts of real glyphs mixed with short-lived fake ones (stage 3).</summary>
    DecoyMix,
}

/// <summary>Turns one target depth map into the depth maps of the individual frames.</summary>
public interface IFrameSplitter
{
    /// <summary>
    /// Splits <paramref name="target"/> into at most <paramref name="frames"/> depth maps; each one is
    /// rendered into a frame with its own random dots.
    /// </summary>
    IReadOnlyList<DepthMap> Split(ComposedDepth target, int frames, Prng rng);
}

/// <summary>A single frame with the full depth.</summary>
public sealed class StaticSplitter : IFrameSplitter
{
    /// <inheritdoc />
    public IReadOnlyList<DepthMap> Split(ComposedDepth target, int frames, Prng rng)
    {
        ArgumentNullException.ThrowIfNull(target);
        return [target.Depth];
    }
}

/// <summary>The full depth in every frame; only the random dots change.</summary>
public sealed class DynamicDotsSplitter : IFrameSplitter
{
    /// <inheritdoc />
    public IReadOnlyList<DepthMap> Split(ComposedDepth target, int frames, Prng rng)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frames);
        return Enumerable.Repeat(target.Depth, frames).ToArray();
    }
}

/// <summary>Finds the splitter for a <see cref="SplitMode"/>.</summary>
public static class FrameSplitters
{
    /// <summary>Whether <paramref name="mode"/> is implemented yet.</summary>
    public static bool IsAvailable(SplitMode mode) => mode is SplitMode.Static or SplitMode.DynamicDots;

    /// <summary>The splitter for <paramref name="mode"/>.</summary>
    /// <exception cref="NotSupportedException">The mode is planned but not implemented yet.</exception>
    public static IFrameSplitter For(SplitMode mode) => mode switch
    {
        SplitMode.Static => new StaticSplitter(),
        SplitMode.DynamicDots => new DynamicDotsSplitter(),
        _ => throw new NotSupportedException($"Split mode {mode} is planned for stage 3 and not implemented yet."),
    };
}
