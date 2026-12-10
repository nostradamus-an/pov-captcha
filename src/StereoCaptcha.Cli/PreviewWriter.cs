using System.Reflection;
using System.Text.Json;

namespace StereoCaptcha.Cli;

/// <summary>What the CLI knows about a generated challenge; also written to challenge.json.</summary>
internal sealed record PreviewInfo(
    string Seed,
    string Answer,
    string Mode,
    int FrameCount,
    int Fps,
    int Width,
    int Height,
    int Period,
    double GenerationMs);

/// <summary>Fills the embedded preview.html template; the page is self-contained (images inlined).</summary>
internal static class PreviewWriter
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static string ToJson(PreviewInfo info) => JsonSerializer.Serialize(info, Json);

    public static string Render(PreviewInfo info, byte[] spritePng, byte[] depthPng)
    {
        var config = new
        {
            info.Seed,
            info.Answer,
            info.Mode,
            info.FrameCount,
            info.Fps,
            info.Width,
            info.Height,
            info.Period,
            info.GenerationMs,
            Sprite = "data:image/png;base64," + Convert.ToBase64String(spritePng),
            Depth = "data:image/png;base64," + Convert.ToBase64String(depthPng),
        };
        // The default encoder escapes <, > and &, so the JSON is safe inside <script>.
        string json = JsonSerializer.Serialize(config, Json);
        return LoadTemplate().Replace("/*__CONFIG__*/null", json, StringComparison.Ordinal);
    }

    private static string LoadTemplate()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("StereoCaptcha.Cli.preview.html")
            ?? throw new InvalidOperationException("Embedded preview.html is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
