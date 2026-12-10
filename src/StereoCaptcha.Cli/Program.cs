using Spectre.Console.Cli;
using StereoCaptcha.Cli;

var app = new CommandApp();
app.Configure(config =>
{
    config.SetApplicationName("stereocaptcha");
    config.AddCommand<GenerateCommand>("generate")
        .WithDescription("Генерує челендж: кадри PNG, спрайт, depth.png і preview.html.")
        .WithExample("generate", "--mode", "dynamic", "--frames", "12", "--fps", "15", "--seed", "42", "--out", "./out");
});
return await app.RunAsync(args);
