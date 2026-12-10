using StereoCaptcha.Depth;
using StereoCaptcha.Encoding;
using StereoCaptcha.Glyphs;
using StereoCaptcha.Stereo;
using StereoCaptcha.Temporal;
using StereoCaptcha.Tests.Support;
using StereoCaptcha.Text;

namespace StereoCaptcha.Tests;

public class DepthComposerTests
{
    private static ComposedDepth Compose(ulong seed)
    {
        var rng = new Prng(seed);
        string text = Alphabet.RandomAnswer(rng, 4);
        GlyphLayoutResult layout = GlyphLayout.Layout(text, 480, 160, 60, rng);
        return DepthComposer.Compose(layout, 480, 160, 60, rng);
    }

    [Fact]
    public void GlyphsAreRaisedAndBackgroundStaysLow()
    {
        ComposedDepth composed = Compose(11);
        ReadOnlySpan<float> z = composed.Depth.Values;
        int glyphPixels = 0;
        for (int i = 0; i < z.Length; i++)
        {
            if (composed.GlyphMask[i])
            {
                glyphPixels++;
                Assert.Equal(DepthComposer.CharacterLevel, z[i]);
            }
            else
            {
                Assert.True(z[i] <= DepthComposer.BackgroundMax || z[i] == DepthComposer.CharacterLevel);
            }
        }
        // Four thick glyphs cover a noticeable but minor part of the image.
        Assert.InRange(glyphPixels, z.Length / 20, z.Length / 3);
    }

    [Fact]
    public void DecoysExistAndDoNotTouchGlyphs()
    {
        for (ulong seed = 0; seed < 50; seed++)
        {
            ComposedDepth composed = Compose(seed);
            ReadOnlySpan<float> z = composed.Depth.Values;
            var decoy = new bool[z.Length];
            int decoyPixels = 0;
            for (int i = 0; i < z.Length; i++)
            {
                if (!composed.GlyphMask[i] && z[i] == DepthComposer.CharacterLevel)
                {
                    decoy[i] = true;
                    decoyPixels++;
                }
            }
            Assert.True(decoyPixels > 0, $"seed {seed}: no decoys");
            Assert.False(Raster.TouchesWithin(decoy, composed.GlyphMask, 480, 160, 1), $"seed {seed}: decoy touches a glyph");
        }
    }
}

public class SirdsRendererTests
{
    private static readonly SirdsParameters Stereo = new();

    [Fact]
    public void FlatDepthRepeatsWithFarPlanePeriod()
    {
        var depth = new DepthMap(480, 40);
        byte[] pixels = SirdsRenderer.Render(depth, Stereo, 8, new Prng(1));
        int s = Stereo.MaxSeparation;
        Assert.Equal(120, s);
        for (int y = 0; y < 40; y++)
        {
            for (int x = 0; x + s < 480; x++)
            {
                Assert.Equal(pixels[y * 480 + x], pixels[y * 480 + x + s]);
            }
        }
    }

    [Fact]
    public void LinkedPixelsShareColour()
    {
        ComposedDepth composed = ComposeSample(3);
        DepthMap depth = composed.Depth;
        byte[] pixels = SirdsRenderer.Render(depth, Stereo, 8, new Prng(9));

        bool[] shadow = OcclusionShadow(depth);
        int checkedPairs = 0, matching = 0;
        for (int y = 0; y < depth.Height; y++)
        {
            for (int x = 0; x < depth.Width; x++)
            {
                if (shadow[y * depth.Width + x])
                {
                    continue;
                }
                int s = Stereo.Separation(depth[x, y]);
                int left = x - (s + (s & y & 1)) / 2;
                if (left < 0 || left + s >= depth.Width)
                {
                    continue;
                }
                checkedPairs++;
                if (pixels[y * depth.Width + left] == pixels[y * depth.Width + left + s])
                {
                    matching++;
                }
            }
        }
        // Outside the occlusion shadows every link must hold; chance level would be 1/8.
        Assert.True(matching > 0.995 * checkedPairs, $"{matching}/{checkedPairs} links hold");
        Assert.True(checkedPairs > depth.Width * depth.Height / 3);
    }

    /// <summary>
    /// Background pixels close to a raised surface. One eye cannot see them, so hidden-surface
    /// removal deliberately leaves them unlinked (random dots), and neither the link check nor
    /// the decoder can expect anything there.
    /// </summary>
    private static bool[] OcclusionShadow(DepthMap depth, int reach = 20)
    {
        var shadow = new bool[depth.Width * depth.Height];
        for (int y = 0; y < depth.Height; y++)
        {
            for (int x = 0; x < depth.Width; x++)
            {
                if (depth[x, y] == DepthComposer.CharacterLevel)
                {
                    continue;
                }
                for (int t = -reach; t <= reach; t++)
                {
                    int xx = x + t;
                    if (xx >= 0 && xx < depth.Width && depth[xx, y] == DepthComposer.CharacterLevel)
                    {
                        shadow[y * depth.Width + x] = true;
                        break;
                    }
                }
            }
        }
        return shadow;
    }

    [Fact]
    public void NaiveDecoderRecoversGlyphsFromStaticFrame()
    {
        // Gate 2 of the roadmap in miniature: a static SIRDS is machine-readable.
        ComposedDepth composed = ComposeSample(4);
        byte[] pixels = SirdsRenderer.Render(composed.Depth, Stereo, 8, new Prng(10));
        int[] sep = StereoDecoder.DecodeSeparations(pixels, 480, 160, Stereo);

        int glyphSep = Stereo.Separation(DepthComposer.CharacterLevel);
        int backgroundSep = Stereo.Separation(DepthComposer.BackgroundMax);
        int threshold = (glyphSep + backgroundSep) / 2;
        bool[] shadow = OcclusionShadow(composed.Depth);

        int glyphHits = 0, glyphTotal = 0, backgroundHits = 0, backgroundTotal = 0;
        for (int y = 0; y < 160; y++)
        {
            for (int x = 70; x < 410; x++)
            {
                int i = y * 480 + x;
                bool decodedNear = sep[i] != 0 && sep[i] <= threshold;
                bool isRaised = composed.Depth.Values[i] == DepthComposer.CharacterLevel;
                if (composed.GlyphMask[i])
                {
                    glyphTotal++;
                    glyphHits += decodedNear ? 1 : 0;
                }
                else if (!isRaised && !shadow[i])
                {
                    backgroundTotal++;
                    backgroundHits += decodedNear ? 0 : 1;
                }
            }
        }
        Assert.True(glyphHits > 0.8 * glyphTotal, $"glyph recall {glyphHits}/{glyphTotal}");
        Assert.True(backgroundHits > 0.9 * backgroundTotal, $"background {backgroundHits}/{backgroundTotal}");
    }

    private static ComposedDepth ComposeSample(ulong seed)
    {
        var rng = new Prng(seed);
        GlyphLayoutResult layout = GlyphLayout.Layout(Alphabet.RandomAnswer(rng, 4), 480, 160, 60, rng);
        return DepthComposer.Compose(layout, 480, 160, 60, rng);
    }
}

public class PngWriterTests
{
    [Theory]
    [InlineData(2, 1)]
    [InlineData(4, 2)]
    [InlineData(8, 4)]
    [InlineData(16, 4)]
    public void IndexedRoundTrips(int colours, int expectedBitDepth)
    {
        const int width = 37, height = 11; // odd width exercises partial bytes at row ends
        var rng = new Prng((ulong)colours);
        var pixels = new byte[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)rng.Next(colours);
        }
        Palette palette = Palette.Gray(colours);

        DecodedPng png = DecodedPng.Decode(PngWriter.WriteIndexed(width, height, pixels, palette));

        Assert.Equal((width, height, expectedBitDepth, 3), (png.Width, png.Height, png.BitDepth, png.ColorType));
        Assert.Equal(palette.Rgb.ToArray(), png.Palette);
        Assert.Equal(pixels, png.Pixels);
    }

    [Fact]
    public void GrayRoundTrips()
    {
        byte[] gray = Enumerable.Range(0, 256 * 3).Select(i => (byte)i).ToArray();
        DecodedPng png = DecodedPng.Decode(PngWriter.WriteGray(256, 3, gray));
        Assert.Equal((8, 0), (png.BitDepth, png.ColorType));
        Assert.Equal(gray, png.Pixels);
    }

    [Fact]
    public void SpriteStacksFramesVertically()
    {
        Challenge c = new ChallengeGenerator().Generate(1, new ChallengeOptions(Frames: 3));
        DecodedPng png = DecodedPng.Decode(SpriteEncoder.Encode(c.Frames, c.Palette));
        Assert.Equal((480, 480), (png.Width, png.Height));
        for (int f = 0; f < 3; f++)
        {
            Assert.Equal(c.Frames[f].Pixels, png.Pixels.AsSpan(f * 480 * 160, 480 * 160).ToArray());
        }
    }
}

public class ChallengeGeneratorTests
{
    private readonly ChallengeGenerator _generator = new();

    [Fact]
    public void SameSeedReproducesChallenge()
    {
        Challenge a = _generator.Generate(918273, new ChallengeOptions());
        Challenge b = _generator.Generate(918273, new ChallengeOptions());
        Assert.Equal(a.Answer, b.Answer);
        Assert.Equal(a.Frames.Count, b.Frames.Count);
        for (int i = 0; i < a.Frames.Count; i++)
        {
            Assert.Equal(a.Frames[i].Pixels, b.Frames[i].Pixels);
        }
        Assert.Equal(a.DebugDepth.Values.ToArray(), b.DebugDepth.Values.ToArray());
    }

    [Fact]
    public void DifferentSeedsGiveDifferentChallenges()
    {
        var answers = Enumerable.Range(0, 50)
            .Select(s => _generator.Generate((ulong)s, new ChallengeOptions(Frames: 1)).Answer)
            .ToHashSet();
        Assert.True(answers.Count >= 48);
    }

    [Fact]
    public void StaticHasOneFrame()
    {
        Challenge c = _generator.Generate(2, new ChallengeOptions(Mode: SplitMode.Static, Frames: 12));
        Assert.Single(c.Frames);
    }

    [Fact]
    public void DynamicDotsChangesDotsButNotDepth()
    {
        Challenge c = _generator.Generate(3, new ChallengeOptions(Mode: SplitMode.DynamicDots, Frames: 6));
        Assert.Equal(6, c.Frames.Count);
        Assert.Equal(6, c.Frames.Select(f => Convert.ToBase64String(f.Pixels)).Distinct().Count());
    }

    [Theory]
    [InlineData(SplitMode.SparseMask)]
    [InlineData(SplitMode.NoiseCancel)]
    [InlineData(SplitMode.DecoyMix)]
    public void PlannedModesAreNotSilentlyFaked(SplitMode mode) =>
        Assert.Throws<NotSupportedException>(() => _generator.Generate(1, new ChallengeOptions(Mode: mode)));

    [Theory]
    [InlineData(0, 12, 15, 480, 8)]
    [InlineData(4, 0, 15, 480, 8)]
    [InlineData(4, 12, 0, 480, 8)]
    [InlineData(4, 12, 15, 300, 8)]
    [InlineData(4, 12, 15, 480, 17)]
    public void InvalidOptionsAreRejected(int length, int frames, int fps, int width, int palette) =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            _generator.Generate(1, new ChallengeOptions(length, SplitMode.DynamicDots, frames, fps, width, PaletteSize: palette)));

    [Fact]
    public void FramesUseOnlyPaletteIndices()
    {
        Challenge c = _generator.Generate(4, new ChallengeOptions(PaletteSize: 4, Frames: 2));
        Assert.Equal(4, c.Palette.Count);
        Assert.All(c.Frames, f => Assert.All(f.Pixels, p => Assert.InRange(p, (byte)0, (byte)3)));
    }
}
