using Spectre.Console.Cli;
using StereoCaptcha.Cli;

var app = new CommandApp();
app.Configure(config =>
{
    config.SetApplicationName("stereocaptcha");
    config.AddCommand<GenerateCommand>("generate")
        .WithDescription("Генерує челендж: кадри PNG, спрайт, depth.png і preview.html.")
        .WithExample("generate", "--mode", "dynamic", "--frames", "12", "--fps", "15", "--seed", "42", "--out", "./out");
    config.AddCommand<SolveCommand>("solve")
        .WithDescription("Запускає атакувальника на кадрах із теки generate і друкує, що він «побачив».")
        .WithExample("solve", "--in", "./out");
    config.AddCommand<BenchCommand>("bench")
        .WithDescription("Проганяє N челенджів через атакувальника: % успіху для 1 кадру, 3 кадрів і всіх кадрів.")
        .WithExample("bench", "--mode", "static", "-n", "500");
});
return await app.RunAsync(args);
