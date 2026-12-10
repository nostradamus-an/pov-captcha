using StereoCaptcha.Depth;
using StereoCaptcha.Stereo;
using StereoCaptcha.Temporal;

namespace StereoCaptcha;

/// <summary>Parameters of a challenge.</summary>
/// <param name="Length">Number of characters in the answer.</param>
/// <param name="Mode">How depth is spread over frames. Defaults to <see cref="SplitMode.DynamicDots"/>
/// until the stage-3 modes exist.</param>
/// <param name="Frames">Number of frames (ignored by <see cref="SplitMode.Static"/>, which always has one).</param>
/// <param name="Fps">Playback rate the widget should use.</param>
/// <param name="Width">Image width in pixels.</param>
/// <param name="Height">Image height in pixels.</param>
/// <param name="EyeSeparation">Eye separation in pixels; sets the pattern period (see <see cref="SirdsParameters"/>).</param>
/// <param name="PaletteSize">Number of grey levels in the dots, 2–16.</param>
public sealed record ChallengeOptions(
    int Length = 4,
    SplitMode Mode = SplitMode.DynamicDots,
    int Frames = 12,
    int Fps = 15,
    int Width = 480,
    int Height = 160,
    int EyeSeparation = 240,
    int PaletteSize = 8)
{
    /// <summary>Throws if any parameter is out of its supported range.</summary>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Length, 1, nameof(Length));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Length, 8, nameof(Length));
        ArgumentOutOfRangeException.ThrowIfLessThan(Frames, 1, nameof(Frames));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Frames, 120, nameof(Frames));
        ArgumentOutOfRangeException.ThrowIfLessThan(Fps, 1, nameof(Fps));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Fps, 60, nameof(Fps));
        ArgumentOutOfRangeException.ThrowIfLessThan(Height, 60, nameof(Height));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Height, 2048, nameof(Height));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Width, 4096, nameof(Width));
        ArgumentOutOfRangeException.ThrowIfLessThan(EyeSeparation, 40, nameof(EyeSeparation));
        ArgumentOutOfRangeException.ThrowIfLessThan(PaletteSize, 2, nameof(PaletteSize));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(PaletteSize, 16, nameof(PaletteSize));
        // Depth can only be shown at least half a period away from either edge.
        if (Width < EyeSeparation * 3 / 2)
        {
            throw new ArgumentOutOfRangeException(nameof(Width), Width,
                $"Width must be at least 1.5 × EyeSeparation ({EyeSeparation * 3 / 2}) to leave room for the glyphs.");
        }
    }
}

/// <summary>One animation frame: palette indices, row by row.</summary>
public sealed record Frame(int Width, int Height, byte[] Pixels);

/// <summary>A generated challenge.</summary>
/// <param name="Answer">The correct answer. Never leaves the server.</param>
/// <param name="Frames">The frames; the only thing the browser receives (as pixels).</param>
/// <param name="Palette">Colours of the frames' palette indices.</param>
/// <param name="Fps">Playback rate.</param>
/// <param name="DebugDepth">The target depth map. Only for the CLI and tests, never for the browser.</param>
public sealed record Challenge(
    string Answer,
    IReadOnlyList<Frame> Frames,
    Palette Palette,
    int Fps,
    DepthMap DebugDepth);

/// <summary>Generates challenges.</summary>
public interface IChallengeGenerator
{
    /// <summary>
    /// Generates a challenge. The result is fully determined by <paramref name="seed"/> and
    /// <paramref name="options"/>, so any odd case can be reproduced in a test.
    /// </summary>
    Challenge Generate(ulong seed, ChallengeOptions options);
}
