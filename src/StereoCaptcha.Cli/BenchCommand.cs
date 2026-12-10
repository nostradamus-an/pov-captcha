using System.ComponentModel;
using System.Diagnostics;
using Spectre.Console;
using Spectre.Console.Cli;
using StereoCaptcha.Solver;
using StereoCaptcha.Solver.Imaging;
using StereoCaptcha.Temporal;

namespace StereoCaptcha.Cli;

internal sealed class BenchSettings : CommandSettings
{
    private static readonly ChallengeOptions Defaults = new();

    [CommandOption("-m|--mode <MODE>")]
    [Description("Режим розбиття на кадри: " + SplitModeNames.Help)]
    [DefaultValue("dynamic")]
    public string Mode { get; init; } = "dynamic";

    [CommandOption("-n|--count <N>")]
    [Description("Кількість челенджів.")]
    [DefaultValue(500)]
    public int Count { get; init; } = 500;

    [CommandOption("-f|--frames <N>")]
    public int Frames { get; init; } = Defaults.Frames;

    [CommandOption("-s|--seed <SEED>")]
    [Description("Перший seed; челенджі беруть seed, seed+1, …")]
    [DefaultValue(1UL)]
    public ulong Seed { get; init; } = 1;

    [CommandOption("--eye <PX>")]
    public int EyeSeparation { get; init; } = Defaults.EyeSeparation;

    [CommandOption("--palette <N>")]
    public int PaletteSize { get; init; } = Defaults.PaletteSize;

    public ChallengeOptions ToOptions(SplitMode mode) =>
        Defaults with { Mode = mode, Frames = Frames, EyeSeparation = EyeSeparation, PaletteSize = PaletteSize };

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
        if (Count < 1)
        {
            return ValidationResult.Error("-n має бути додатним.");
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

/// <summary>Runs the attacker over many challenges and reports how often each strategy wins.</summary>
internal sealed class BenchCommand : Command<BenchSettings>
{
    public override int Execute(CommandContext context, BenchSettings settings, CancellationToken cancellationToken)
    {
        SplitModeNames.TryParse(settings.Mode, out SplitMode mode);
        ChallengeOptions options = settings.ToOptions(mode);
        var generator = new ChallengeGenerator();
        var solver = new StereoSolver(options.Length);
        _ = GlyphClassifier.Default; // build templates before timing

        AttackStrategy[] strategies = mode == SplitMode.Static
            ? [AttackStrategy.OneFrame]
            : Enum.GetValues<AttackStrategy>();
        var solved = new int[strategies.Length];
        var characters = new int[strategies.Length];
        var ticks = new long[strategies.Length];
        int done = 0;
        var confusions = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();

        var total = Stopwatch.StartNew();
        AnsiConsole.Progress()
            .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new RemainingTimeColumn())
            .Start(ctx =>
            {
                ProgressTask task = ctx.AddTask($"bench {mode}", maxValue: settings.Count);
                Parallel.For(0, settings.Count, new ParallelOptions { CancellationToken = cancellationToken }, i =>
                {
                    Challenge c = generator.Generate(settings.Seed + (ulong)i, options);
                    GrayImage[] frames = c.Frames.Select(f => GrayImage.FromFrame(f, c.Palette)).ToArray();
                    for (int s = 0; s < strategies.Length; s++)
                    {
                        long start = Stopwatch.GetTimestamp();
                        string guess = solver.Solve(frames, strategies[s]).Guess;
                        Interlocked.Add(ref ticks[s], Stopwatch.GetTimestamp() - start);
                        if (guess == c.Answer)
                        {
                            Interlocked.Increment(ref solved[s]);
                        }
                        Interlocked.Add(ref characters[s], guess.Zip(c.Answer).Count(p => p.First == p.Second));
                        foreach ((char got, char want) in guess.Zip(c.Answer))
                        {
                            if (got != want)
                            {
                                confusions.AddOrUpdate($"{want}→{got}", 1, (_, v) => v + 1);
                            }
                        }
                    }
                    task.Value = Interlocked.Increment(ref done);
                });
            });
        total.Stop();

        var table = new Table().Border(TableBorder.Rounded)
            .AddColumn("Атака")
            .AddColumn(new TableColumn("Розв'язано").RightAligned())
            .AddColumn(new TableColumn("Символів вгадано").RightAligned())
            .AddColumn(new TableColumn("мс / спроба").RightAligned());
        for (int s = 0; s < strategies.Length; s++)
        {
            double rate = 100.0 * solved[s] / settings.Count;
            double charRate = 100.0 * characters[s] / (settings.Count * options.Length);
            double ms = ticks[s] * 1000.0 / Stopwatch.Frequency / settings.Count;
            table.AddRow(
                Describe(strategies[s]),
                $"{rate:F1}% ({solved[s]}/{settings.Count})",
                $"{charRate:F1}%",
                $"{ms:F0}");
        }

        ulong lastSeed = settings.Seed + (ulong)settings.Count - 1;
        double guessRate = 100.0 / Math.Pow(24, options.Length);
        AnsiConsole.MarkupLineInterpolated(
            $"[bold]{mode}[/], {options.Frames} кадрів, seed {settings.Seed}…{lastSeed}, випадкове вгадування: {guessRate:G2}%");
        AnsiConsole.Write(table);
        if (!confusions.IsEmpty)
        {
            string top = string.Join(", ", confusions.OrderByDescending(p => p.Value).Take(10).Select(p => $"{p.Key} ×{p.Value}"));
            AnsiConsole.MarkupLineInterpolated($"[grey]Найчастіші помилки (правильний→прочитаний), усі атаки: {top}[/]");
        }
        AnsiConsole.MarkupLineInterpolated($"[grey]Загалом {total.Elapsed.TotalSeconds:F1} с[/]");
        return 0;
    }

    internal static string Describe(AttackStrategy s) => s switch
    {
        AttackStrategy.OneFrame => "1 кадр",
        AttackStrategy.ThreeFrames => "3 кадри разом",
        AttackStrategy.AllAveraged => "усі кадри, усереднені",
        AttackStrategy.AllFused => "усі кадри, декодовані разом",
        _ => s.ToString(),
    };
}
