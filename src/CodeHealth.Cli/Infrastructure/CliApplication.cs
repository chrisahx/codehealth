using CodeHealth.Cli.Commands.Analyze;
using CodeHealth.Cli.Errors;
using CodeHealth.Cli.Infrastructure.DependencyInjection;
using CodeHealth.Cli.Infrastructure.Terminal;
using CodeHealth.Cli.Input;
using CodeHealth.Cli.Output;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console.Cli;

namespace CodeHealth.Cli.Infrastructure;

public static class CliApplication
{
    public static async Task<int> RunAsync(string[] args, ITerminal terminal, CancellationToken cancellationToken = default)
    {
        var output = new ResultWriter(terminal);
        var format = OutputFormatDetection.Detect(args);
        try
        {
            var normalized = CliArguments.Normalize(args);
            if (normalized.IsError)
                return output.WriteErrors(normalized.Errors, format);

            var services = new ServiceCollection();
            services.AddSingleton(terminal);
            services.AddSingleton<IResultWriter>(output);
            services.AddSingleton<IInputFileSystem, InputFileSystem>();
            services.AddSingleton<IInputResolver, InputResolver>();
            services.AddSingleton<IReferenceResolver, ReferenceResolver>();
            services.AddCodeHealthAnalyzer();

            var app = new CommandApp(new TypeRegistrar(services));
            app.Configure(config =>
            {
                config.SetApplicationName("codehealth");
                config.SetApplicationVersion(typeof(CliApplication).Assembly.GetName().Version?.ToString(3) ?? "0.1.0");
                config.ConfigureConsole(TerminalConsole.Create(terminal.Output, terminal.IsOutputRedirected, terminal.NoColor));
                config.PropagateExceptions();
                config.UseStrictParsing();

                config.AddCommand<AnalyzeCommand>("analyze")
                    .WithDescription("Inspect source syntax using an explicitly selected Tree-sitter grammar.")
                    .WithExample("analyze", "src/Foo.cs", "--language", "csharp", "--format", "json");
            });
            var code = await app.RunAsync(normalized.Value, cancellationToken);
            return cancellationToken.IsCancellationRequested
                ? output.WriteErrors([CliErrors.Cancelled], format)
                : code;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return output.WriteErrors([CliErrors.Cancelled], format);
        }
        catch (CommandParseException exception)
        {
            return output.WriteErrors([CliErrors.Arguments(exception.Message)], format);
        }
        catch (Exception)
        {
            return output.WriteErrors([CliErrors.Unexpected], format);
        }
    }
}
