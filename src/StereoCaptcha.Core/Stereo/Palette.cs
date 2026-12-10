namespace StereoCaptcha.Stereo;

/// <summary>Colours a frame's palette indices map to.</summary>
public sealed class Palette
{
    private readonly byte[] _rgb;

    private Palette(byte[] rgb) => _rgb = rgb;

    /// <summary>Number of colours.</summary>
    public int Count => _rgb.Length / 3;

    /// <summary>Colours as consecutive R, G, B bytes.</summary>
    public ReadOnlySpan<byte> Rgb => _rgb;

    /// <summary>
    /// <paramref name="count"/> grey levels evenly spread between <paramref name="darkest"/> and
    /// <paramref name="lightest"/>. A narrower range lowers the contrast between frames, which
    /// matters for flicker (WCAG 2.3.1).
    /// </summary>
    public static Palette Gray(int count, byte darkest = 40, byte lightest = 215)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 256);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(darkest, lightest);

        var rgb = new byte[count * 3];
        for (int i = 0; i < count; i++)
        {
            byte level = (byte)Math.Round(darkest + (lightest - darkest) * (double)i / (count - 1));
            rgb[3 * i] = rgb[3 * i + 1] = rgb[3 * i + 2] = level;
        }
        return new Palette(rgb);
    }
}
