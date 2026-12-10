using StereoCaptcha.Glyphs;
using StereoCaptcha.Text;

namespace StereoCaptcha.Tests;

public class PrngTests
{
    [Fact]
    public void SameSeedGivesSameSequence()
    {
        var a = new Prng(123);
        var b = new Prng(123);
        for (int i = 0; i < 1000; i++)
        {
            Assert.Equal(a.NextUInt64(), b.NextUInt64());
        }
    }

    [Fact]
    public void OutputIsPinned()
    {
        // Guards against accidental changes to the algorithm: they would silently change
        // every challenge reproduced from a stored seed.
        var rng = new Prng(42);
        // Reference values from an independent xoshiro256** + SplitMix64 implementation.
        Assert.Equal([1546998764402558742UL, 6990951692964543102UL], new[] { rng.NextUInt64(), rng.NextUInt64() });
    }

    [Fact]
    public void NextStaysInRangeAndCoversIt()
    {
        var rng = new Prng(7);
        var seen = new int[24];
        for (int i = 0; i < 24_000; i++)
        {
            seen[rng.Next(24)]++;
        }
        // Each bucket expects 1000; a bias or an unreachable value would show up here.
        Assert.All(seen, count => Assert.InRange(count, 850, 1150));
    }

    [Fact]
    public void NextDoubleIsInUnitInterval()
    {
        var rng = new Prng(1);
        for (int i = 0; i < 10_000; i++)
        {
            Assert.InRange(rng.NextDouble(), 0.0, 0.9999999999999999);
        }
    }
}

public class AlphabetTests
{
    [Fact]
    public void HasTwentyFourCharactersWithoutLookAlikes()
    {
        Assert.Equal(24, Alphabet.Characters.Length);
        Assert.Equal(Alphabet.Characters.Length, Alphabet.Characters.Distinct().Count());
        foreach (char c in "0O1IL2Z5S8BQ")
        {
            Assert.False(Alphabet.Contains(c), $"'{c}' should not be in the alphabet");
        }
    }

    [Fact]
    public void RandomAnswerUsesOnlyAlphabet()
    {
        var rng = new Prng(5);
        for (int i = 0; i < 500; i++)
        {
            string answer = Alphabet.RandomAnswer(rng, 4);
            Assert.Equal(4, answer.Length);
            Assert.All(answer, c => Assert.True(Alphabet.Contains(c)));
        }
    }

    [Theory]
    [InlineData("k7mw", "K7MW")]
    [InlineData(" K7 mw\t", "K7MW")]
    public void NormalizeIgnoresCaseAndSpaces(string input, string expected) =>
        Assert.Equal(expected, Alphabet.Normalize(input));
}

public class StrokeFontTests
{
    [Fact]
    public void EveryAlphabetCharacterHasAGlyph()
    {
        Assert.Equal(Alphabet.Characters.Order(), StrokeFont.SupportedCharacters.Order());
    }

    [Fact]
    public void GlyphPointsStayOnTheGrid()
    {
        foreach (char c in Alphabet.Characters)
        {
            IReadOnlyList<Polyline> strokes = StrokeFont.Get(c);
            Assert.NotEmpty(strokes);
            Assert.All(strokes.SelectMany(s => s.Points), p =>
            {
                Assert.InRange(p.X, 0, StrokeFont.CellWidth);
                Assert.InRange(p.Y, 0, StrokeFont.CellHeight);
            });
        }
    }

    [Fact]
    public void LayoutKeepsGlyphsInsideMarginsAndImage()
    {
        const int width = 480, height = 160, margin = 60;
        for (ulong seed = 0; seed < 200; seed++)
        {
            var rng = new Prng(seed);
            string text = Alphabet.RandomAnswer(rng, 4);
            GlyphLayoutResult layout = GlyphLayout.Layout(text, width, height, margin, rng);
            double r = layout.StrokeRadius;
            // Jitter and rotation may push a corner a little past the nominal box.
            const double slack = 12;
            Assert.All(layout.Glyphs.SelectMany(g => g.Strokes).SelectMany(s => s.Points), p =>
            {
                Assert.InRange(p.X - r, margin - slack, width - margin + slack);
                Assert.InRange(p.Y, r - 0.01, height - r + 0.01);
            });
        }
    }
}
