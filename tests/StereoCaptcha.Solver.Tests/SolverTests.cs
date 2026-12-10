using StereoCaptcha.Depth;
using StereoCaptcha.Encoding;
using StereoCaptcha.Solver.Imaging;
using StereoCaptcha.Stereo;
using StereoCaptcha.Temporal;

namespace StereoCaptcha.Solver.Tests;

public class PngReaderTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void ReadsIndexedPngsFromTheGenerator(int colours)
    {
        const int width = 33, height = 7;
        var rng = new Prng((ulong)colours);
        byte[] indices = Enumerable.Range(0, width * height).Select(_ => (byte)rng.Next(colours)).ToArray();
        Palette palette = Palette.Gray(colours);

        GrayImage image = PngReader.Read(PngWriter.WriteIndexed(width, height, indices, palette));

        Assert.Equal((width, height), (image.Width, image.Height));
        for (int i = 0; i < indices.Length; i++)
        {
            Assert.Equal(palette.Rgb[3 * indices[i]] / 255f, image.Pixels[i], 3);
        }
    }

    [Fact]
    public void ReadsGreyscale()
    {
        byte[] gray = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        GrayImage image = PngReader.Read(PngWriter.WriteGray(16, 16, gray));
        Assert.Equal(gray.Select(g => g / 255f), image.Pixels);
    }

    [Fact]
    public void RejectsNonPng() =>
        Assert.Throws<InvalidDataException>(() => PngReader.Read("GIF89a not a png"u8));
}

public class DisparityDecoderTests
{
    private static readonly SirdsParameters Stereo = new();

    [Fact]
    public void SeparationRangeCoversGlyphsAndBackground()
    {
        Challenge c = new ChallengeGenerator().Generate(7, new ChallengeOptions(Mode: SplitMode.Static));
        (int _, int min, int max) = DisparityDecoder.EstimateSeparationRange([GrayImage.FromFrame(c.Frames[0], c.Palette)]);

        Assert.InRange(Stereo.Separation(DepthComposer.CharacterLevel), min, max);
        Assert.InRange(Stereo.MaxSeparation, min, max);
    }

    [Fact]
    public void DecodedMaskMatchesTrueGlyphs()
    {
        // Regression guard for the occlusion-shadow fix: without "undecided" pixels the mask
        // came out about 50% too large (precision ≈ 66%).
        var generator = new ChallengeGenerator();
        long tp = 0, fp = 0, fn = 0;
        for (ulong seed = 1; seed <= 10; seed++)
        {
            Challenge c = generator.Generate(seed, new ChallengeOptions(Mode: SplitMode.Static));
            DisparityMap map = DisparityDecoder.Decode([GrayImage.FromFrame(c.Frames[0], c.Palette)]);
            bool[] mask = GlyphSegmenter.RaisedMask(map);
            for (int i = 0; i < mask.Length; i++)
            {
                int x = i % map.Width;
                if (x < map.ValidLeft || x > map.ValidRight)
                {
                    continue;
                }
                bool truth = c.DebugDepth.Values[i] == DepthComposer.CharacterLevel;
                if (mask[i] && truth) tp++;
                else if (mask[i]) fp++;
                else if (truth) fn++;
            }
        }
        double precision = (double)tp / (tp + fp), recall = (double)tp / (tp + fn);
        Assert.True(precision > 0.85, $"precision {precision:P1}");
        Assert.True(recall > 0.85, $"recall {recall:P1}");
    }
}

public class StereoSolverTests
{
    private readonly ChallengeGenerator _generator = new();
    private readonly StereoSolver _solver = new();

    [Fact]
    public void ReadsStaticStereogramsReliably()
    {
        // Gate 2 of the roadmap: a static SIRDS is machine-readable (bench: ~94% on 500).
        int solved = 0;
        const int n = 30;
        for (ulong seed = 1; seed <= n; seed++)
        {
            Challenge c = _generator.Generate(seed, new ChallengeOptions(Mode: SplitMode.Static));
            GrayImage[] frames = [GrayImage.FromFrame(c.Frames[0], c.Palette)];
            if (_solver.Solve(frames, AttackStrategy.OneFrame).Guess == c.Answer)
            {
                solved++;
            }
        }
        Assert.True(solved >= 0.8 * n, $"solved {solved}/{n}");
    }

    [Theory]
    [InlineData(AttackStrategy.OneFrame)]
    [InlineData(AttackStrategy.AllAveraged)]
    [InlineData(AttackStrategy.AllFused)]
    public void DynamicDotsAddsNoProtection(AttackStrategy strategy)
    {
        // Every DynamicDots frame holds the full depth, and so does their average.
        int solved = 0;
        const int n = 10;
        for (ulong seed = 100; seed < 100 + n; seed++)
        {
            Challenge c = _generator.Generate(seed, new ChallengeOptions(Mode: SplitMode.DynamicDots, Frames: 4));
            GrayImage[] frames = c.Frames.Select(f => GrayImage.FromFrame(f, c.Palette)).ToArray();
            if (_solver.Solve(frames, strategy).Guess == c.Answer)
            {
                solved++;
            }
        }
        Assert.True(solved >= 7, $"solved {solved}/{n}");
    }

    [Fact]
    public void OcrReadsPerfectMasks()
    {
        // Separates OCR quality from decoding quality: the glyphs straight from the depth map.
        int solved = 0;
        const int n = 40;
        for (ulong seed = 1; seed <= n; seed++)
        {
            Challenge c = _generator.Generate(seed, new ChallengeOptions(Mode: SplitMode.Static));
            var mask = new bool[480 * 160];
            for (int i = 0; i < mask.Length; i++)
            {
                mask[i] = c.DebugDepth.Values[i] == DepthComposer.CharacterLevel;
            }
            GlyphSegmenter.RemoveSmallComponents(mask, 480, 160, 800);
            if (_solver.Read(mask, 480, 160) == c.Answer)
            {
                solved++;
            }
        }
        Assert.True(solved >= 0.85 * n, $"solved {solved}/{n}");
    }

    [Fact]
    public void BlankImageGivesNoAnswer()
    {
        var flat = new GrayImage(480, 160, new float[480 * 160]);
        Assert.Equal("????", _solver.Solve([flat], AttackStrategy.OneFrame).Guess);
    }
}
