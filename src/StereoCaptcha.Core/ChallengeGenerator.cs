using StereoCaptcha.Depth;
using StereoCaptcha.Glyphs;
using StereoCaptcha.Stereo;
using StereoCaptcha.Temporal;
using StereoCaptcha.Text;

namespace StereoCaptcha;

/// <summary>
/// The generation pipeline: answer → glyphs → depth map → frame split → SIRDS per frame.
/// </summary>
public sealed class ChallengeGenerator : IChallengeGenerator
{
    /// <inheritdoc />
    public Challenge Generate(ulong seed, ChallengeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        // Every stage draws from its own fork of the seed.
        var root = new Prng(seed);
        Prng answerRng = root.Fork(), glyphRng = root.Fork(), depthRng = root.Fork(),
             splitRng = root.Fork(), dotsRng = root.Fork();

        var stereo = new SirdsParameters(options.EyeSeparation);
        // Depth is only visible at least half a period from either edge.
        int marginX = (stereo.MaxSeparation + 1) / 2;

        string answer = Alphabet.RandomAnswer(answerRng, options.Length);
        GlyphLayoutResult layout = GlyphLayout.Layout(answer, options.Width, options.Height, marginX, glyphRng);
        ComposedDepth target = DepthComposer.Compose(layout, options.Width, options.Height, marginX, depthRng);

        IReadOnlyList<DepthMap> maps = FrameSplitters.For(options.Mode).Split(target, options.Frames, splitRng);

        var frames = new Frame[maps.Count];
        for (int i = 0; i < maps.Count; i++)
        {
            byte[] pixels = SirdsRenderer.Render(maps[i], stereo, options.PaletteSize, dotsRng);
            frames[i] = new Frame(options.Width, options.Height, pixels);
        }

        return new Challenge(answer, frames, Palette.Gray(options.PaletteSize), options.Fps, target.Depth);
    }
}
