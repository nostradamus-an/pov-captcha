namespace StereoCaptcha.Depth;

/// <summary>
/// Per-pixel depth in [0, 1]: 0 is the far plane, 1 the nearest plane a stereogram can show.
/// </summary>
public sealed class DepthMap
{
    private readonly float[] _values;

    /// <summary>Creates a map filled with zeros (the far plane).</summary>
    public DepthMap(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
        _values = new float[width * height];
    }

    private DepthMap(int width, int height, float[] values)
    {
        Width = width;
        Height = height;
        _values = values;
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>Row-major values, <c>y * Width + x</c>.</summary>
    public Span<float> Values => _values;

    /// <summary>Depth at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public float this[int x, int y]
    {
        get => _values[y * Width + x];
        set => _values[y * Width + x] = value;
    }

    /// <summary>A deep copy.</summary>
    public DepthMap Clone() => new(Width, Height, (float[])_values.Clone());

    /// <summary>Depth as 8-bit grey levels (near = white), for debugging images.</summary>
    public byte[] ToGrayscale()
    {
        var gray = new byte[_values.Length];
        for (int i = 0; i < gray.Length; i++)
        {
            gray[i] = (byte)Math.Round(Math.Clamp(_values[i], 0f, 1f) * 255f);
        }
        return gray;
    }
}
