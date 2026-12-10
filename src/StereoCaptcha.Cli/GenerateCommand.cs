using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Spectre.Console;
using Spectre.Console.Cli;
using StereoCaptcha.Encoding;
using StereoCaptcha.Stereo;
using StereoCaptcha.Temporal;

namespace StereoCaptcha.Cli;

internal sealed class GenerateSettings : CommandSettings
{
    private static readonly ChallengeOptions Defaults = new();

    [CommandOption("-m|--mode <MODE>")]
    [Description("Режим розбиття на кадри: " + SplitModeNames.Help)]
    [DefaultValue("dynamic")]
    public string Mode { get; init; } = "dynamic";

    [CommandOption("-f|--frames <N>")]
    [Description("Кількість кадрів (static завжди має 1).")]
    public int Frames { get; init; } = Defaults.Frames;

    [CommandOption("--fps <N>")]
    [Description("Частота кадрів у прев'ю.")]
    public int Fps { get; init; } = Defaults.Fps;

    [CommandOption("-s|--seed <SEED>")]
    [Description("Seed (ulong). Без нього береться випадковий.")]
    public ulong? Seed { get; init; }

    [CommandOption("-o|--out <DIR>")]
    [Description("Тека для результатів.")]
    [DefaultValue("./out")]
    public string Out { get; init; } = "./out";

    [CommandOption("--length <N>")]
    [Description("Кількість символів.")]
    public int Length { get; init; } = Defaults.Length;

    [CommandOption("--width <PX>")]
    public int Width { get; init; } = Defaults.Width;

    [CommandOption("--height <PX>")]
    public int Height { get; init; } = Defaults.Height;

    [CommandOption("--eye <PX>")]
    [Description("Відстань між очима в пікселях; задає період візерунка (E/2 … 0.4E).")]
    public int EyeSeparation { get; init; } = Defaults.EyeSeparation;

    [CommandOption("--palette <N>")]
    [Description("Кількість рівнів сірого, 2–16.")]
    public int PaletteSize { get; init; } = Defaults.PaletteSize;

    [CommandOption("--no-open")]
    [Description("Не відкривати preview.html у браузері.")]
    public bool NoOpen { get; init; }

    public ChallengeOptions ToOptions(SplitMode mode) =>
        new(Length, mode, Frames, Fps, Width, Height, EyeSeparation, PaletteSize);

    public override ValidationResult Validate()
    {
        if (!SplitModeNames.TryParse(Mode, out SplitMode mode))
        {
            return ValidationResult.Error($"Невідомий режим '{Mode}'. Можливі: {SplitModeNames.Help}.");
        }
        if (!FrameSplitters.IsAvailable(mode))
        {
            return ValidationResult.Error($"Режим {mode} з'явиться на етапі 3. Зараз доступні: static, dynamic.");
        }
        try
        {
            ToOptions(mode).Validate();
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return ValidationResult.Error(ex.Message);
        }
        return ValidationResult.Success();
    }
}

internal sealed class GenerateCommand : Command<GenerateSettings>
{
    public override int Execute(CommandContext context, GenerateSettings settings, CancellationToken cancellationToken)
    {
        SplitModeNames.TryParse(settings.Mode, out SplitMode mode);
        ChallengeOptions options = settings.ToOptions(mode);
        ulong seed = settings.Seed ?? BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));

        var stopwatch = Stopwatch.StartNew();
        Challenge challenge = new ChallengeGenerator().Generate(seed, options);
        stopwatch.Stop();

        string outDir = Path.GetFullPath(settings.Out);
        string framesDir = Path.Combine(outDir, "frames");
        Directory.CreateDirectory(framesDir);
        foreach (string old in Directory.EnumerateFiles(framesDir, "frame-*.png"))
        {
            File.Delete(old);
        }

        for (int i = 0; i < challenge.Frames.Count; i++)
        {
            Frame f = challenge.Frames[i];
            File.WriteAllBytes(
                Path.Combine(framesDir, $"frame-{i:D3}.png"),
                PngWriter.WriteIndexed(f.Width, f.Height, f.Pixels, challenge.Palette));
        }

        byte[] sprite = SpriteEncoder.Encode(challenge.Frames, challenge.Palette);
        byte[] depth = PngWriter.WriteGray(options.Width, options.Height, challenge.DebugDepth.ToGrayscale());
        File.WriteAllBytes(Path.Combine(outDir, "sprite.png"), sprite);
        File.WriteAllBytes(Path.Combine(outDir, "depth.png"), depth);

        var info = new PreviewInfo(
            Seed: seed.ToString(CultureInfo.InvariantCulture),
            Answer: challenge.Answer,
            Mode: mode.ToString(),
            FrameCount: challenge.Frames.Count,
            Fps: challenge.Fps,
            Width: options.Width,
            Height: options.Height,
            Period: new SirdsParameters(options.EyeSeparation).MaxSeparation,
            GenerationMs: Math.Round(stopwatch.Elapsed.TotalMilliseconds, 1));

        string previewPath = Path.Combine(outDir, "preview.html");
        File.WriteAllText(previewPath, PreviewWriter.Render(info, sprite, depth));
        File.WriteAllText(Path.Combine(outDir, "challenge.json"), PreviewWriter.ToJson(info));

        var table = new Table().Border(TableBorder.Rounded).HideHeaders().AddColumns("", "");
        table.AddRow("Режим", mode.ToString());
        table.AddRow("Кадри", $"{challenge.Frames.Count} × {options.Width}×{options.Height}, {challenge.Fps} fps");
        table.AddRow("Seed", info.Seed);
        table.AddRow("Генерація", $"{info.GenerationMs} мс");
        table.AddRow("Спрайт", $"{sprite.Length / 1024.0:F1} КБ");
        table.AddRow("Відповідь", "[grey]прихована: кнопка в прев'ю або challenge.json[/]");
        AnsiConsole.Write(table);
        AnsiConsole.MarkupLineInterpolated($"Записано в [link]{outDir}[/]");

        if (!settings.NoOpen)
        {
            Process.Start(new ProcessStartInfo(previewPath) { UseShellExecute = true });
            AnsiConsole.MarkupLine("Відкрито preview.html у браузері. Сфокусуй погляд «крізь» екран.");
        }
        return 0;
    }
}
