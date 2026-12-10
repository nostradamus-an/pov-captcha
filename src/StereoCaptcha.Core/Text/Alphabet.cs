namespace StereoCaptcha.Text;

/// <summary>
/// Characters a challenge may contain. Look-alike pairs are left out entirely
/// (0/O, 1/I/L, 2/Z, 5/S, 8/B) and Q is dropped too, which leaves 24 characters:
/// 24⁴ ≈ 331 thousand answers of length 4.
/// </summary>
public static class Alphabet
{
    /// <summary>All allowed characters, upper case.</summary>
    public const string Characters = "34679ACDEFGHJKMNPRTUVWXY";

    /// <summary>Whether <paramref name="c"/> (upper case) may appear in an answer.</summary>
    public static bool Contains(char c) => Characters.Contains(c, StringComparison.Ordinal);

    /// <summary>Draws a random answer of <paramref name="length"/> characters.</summary>
    public static string RandomAnswer(Prng rng, int length)
    {
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        return string.Create(length, rng, static (span, r) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = Characters[r.Next(Characters.Length)];
            }
        });
    }

    /// <summary>
    /// Brings user input to the answer's form: drops whitespace and upper-cases letters,
    /// so "k7 mw" matches "K7MW".
    /// </summary>
    public static string Normalize(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return string.Concat(input.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
    }
}
