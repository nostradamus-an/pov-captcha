using StereoCaptcha.Temporal;

namespace StereoCaptcha.Cli;

/// <summary>Short command-line names of the split modes ("sparse" → <see cref="SplitMode.SparseMask"/>).</summary>
internal static class SplitModeNames
{
    private static readonly Dictionary<string, SplitMode> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["static"] = SplitMode.Static,
        ["dynamic"] = SplitMode.DynamicDots,
        ["dynamicdots"] = SplitMode.DynamicDots,
        ["sparse"] = SplitMode.SparseMask,
        ["sparsemask"] = SplitMode.SparseMask,
        ["noise"] = SplitMode.NoiseCancel,
        ["noisecancel"] = SplitMode.NoiseCancel,
        ["decoy"] = SplitMode.DecoyMix,
        ["decoymix"] = SplitMode.DecoyMix,
    };

    public const string Help = "static | dynamic | sparse | noise | decoy";

    public static bool TryParse(string? name, out SplitMode mode) =>
        Names.TryGetValue(name ?? string.Empty, out mode);
}
