using CodeHealth.Cli.Errors;
using CodeHealth.Cli.Input;
using CodeHealth.Cli.Output;
using Spectre.Console.Cli;

namespace CodeHealth.Cli.Commands.Analyze;

public sealed class AnalyzeCommand(IInputResolver input, IResultWriter output) : AsyncCommand<AnalyzeSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, AnalyzeSettings settings, CancellationToken cancellationToken)
    {
        if (!settings.HasValidFormat)
            return output.WriteErrors([CliErrors.Arguments("Output format must be 'text' or 'json'.")], settings.Format);

        var sources = await input.ResolveAsync(new InputRequest(settings.Files, settings.FilesFrom), cancellationToken);
        if (sources.IsError)
            return output.WriteErrors(sources.Errors, settings.Format);

        cancellationToken.ThrowIfCancellationRequested();
        // Replace this outcome with analyzer execution when analysis is implemented.
        return output.WriteErrors([CliErrors.NotImplemented], settings.Format);
    }
}
