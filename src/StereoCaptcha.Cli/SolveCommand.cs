using System.ComponentModel;
using System.Text.Json;
using Spectre.Console;
using Spectre.Console.Cli;
using StereoCaptcha.Encoding;
using StereoCaptcha.Solver;
using StereoCaptcha.Solver.Imaging;

namespace StereoCaptcha.Cli;

internal sealed class SolveSettings : CommandSettings
{
    [CommandOption("-i|--in <DIR>")]
    [Description("Тека, яку записав generate.")]
    [DefaultValue("./out")]
    public string In { get; init; } = "./out";
}

/// <summary>Attacks a generated challenge from its sprite, as a bot would, and shows what it saw.</summary>
internal sealed class SolveCommand : Command<SolveSettings>
{
    public override int Execute(CommandContext context, SolveSettings settings, CancellationToken cancellationToken)
    {
        string dir = Path.GetFullPath(settings.In);
        string spritePath = Path.Combine(dir, "sprite.png");
        string infoPath = Path.Combine(dir, "challenge.json");
        if (!File.Exists(spritePath) || !File.Exists(infoPath))
        {
            AnsiConsole.MarkupLineInterpolated($"[red]У {dir} немає sprite.png і challenge.json. Спершу запусти generate.[/]");
            return 1;
        }

        // The attacker uses only what the API also returns: the sprite plus frame size and count.
        // The answer is read solely to mark the result.
        using JsonDocument info = JsonDocument.Parse(File.ReadAllText(infoPath));
        JsonElement root = info.RootElement;
        int width = root.GetProperty("width").GetInt32();
        int height = root.GetProperty("height").GetInt32();
        int frameCount = root.GetProperty("frameCount").GetInt32();
        string answer = root.GetProperty("answer").GetString() ?? "";

        GrayImage sprite = PngReader.Read(File.ReadAllBytes(spritePath));
        GrayImage[] frames = Enumerable.Range(0, frameCount)
            .Select(i => new GrayImage(width, height, sprite.Pixels.AsSpan(i * width * height, width * height).ToArray()))
            .ToArray();

        var solver = new StereoSolver(answer.Length);
        var table = new Table().Border(TableBorder.Rounded).AddColumns("Атака", "Побачив", "");
        AttackStrategy[] strategies = frameCount == 1 ? [AttackStrategy.OneFrame] : Enum.GetValues<AttackStrategy>();
        foreach (AttackStrategy strategy in strategies)
        {
            SolveResult result = solver.Solve(frames, strategy);
            bool ok = result.Guess == answer;
            table.AddRow(BenchCommand.Describe(strategy), result.Guess, ok ? "[green]✔[/]" : "[red]✘[/]");

            string name = strategy.ToString().ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(dir, $"solver-{name}-depth.png"),
                PngWriter.WriteGray(width, height, result.Disparity.ToGrayscale()));
            File.WriteAllBytes(Path.Combine(dir, $"solver-{name}-mask.png"),
                PngWriter.WriteGray(width, height, result.RaisedMask.Select(m => m ? (byte)255 : (byte)0).ToArray()));
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLineInterpolated($"Правильна відповідь: [bold]{answer}[/]");
        AnsiConsole.MarkupLineInterpolated($"[grey]Що побачив атакувальник: solver-*-depth.png і solver-*-mask.png у {dir}[/]");
        return 0;
    }
}
