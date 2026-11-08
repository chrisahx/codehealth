using CodeHealth.Analyzer;
using CodeHealth.Cli.Errors;
using CodeHealth.Cli.Input;
using CodeHealth.Cli.Output;
using Spectre.Console.Cli;

namespace CodeHealth.Cli.Commands.Analyze;

public sealed class AnalyzeCommand(IInputResolver input, IResultWriter output, IInputFileSystem files, ICodeAnalyzer analyzer) : AsyncCommand<AnalyzeSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, AnalyzeSettings settings, CancellationToken cancellationToken)
    {
        if (!settings.HasValidFormat)
            return output.WriteErrors(
                [
                    CliErrors.Arguments("Output format must be 'text' or 'json'.")
                ], settings.Format);

        // Match names only: Enum.TryParse would also accept numeric values and comma combinations.
        var languageName = Enum.GetNames<AnalysisLanguage>()
            .FirstOrDefault(name => string.Equals(
                name, settings.Language, StringComparison.OrdinalIgnoreCase));
        if (languageName is null)
            return output.WriteErrors(
                [
                    CliErrors.Arguments("Specify a supported --language. See analyze --help for available grammars.")
                ], settings.Format);

        var language = Enum.Parse<AnalysisLanguage>(languageName);

        var sources = await input.ResolveAsync(
            new InputRequest(settings.Files,
            settings.FilesFrom), cancellationToken);

        if (sources.IsError)
            return output.WriteErrors(sources.Errors, settings.Format);

        var results = new List<SourceAnalysis>();
        foreach (var source in sources.Value)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string content;
            var target = source is FileInputSource file ? file.Path : "stdin";
            if (source is StandardInputSource stdin)
                content = stdin.Content;
            else
            {
                try
                {
                    using var reader = files.OpenText(target);
                    content = await reader.ReadToEndAsync(cancellationToken).WaitAsync(cancellationToken);
                }
                catch (Exception exception) when (
                    exception is IOException or
                    UnauthorizedAccessException or
                    ArgumentException or NotSupportedException)
                {
                    var error = exception is FileNotFoundException or DirectoryNotFoundException
                        ? CliErrors.FileNotFound(target) : CliErrors.ReadFailure(target);
                    return output.WriteErrors([error], settings.Format);
                }
            }
            results.Add(new SourceAnalysis(
                Source: target,
                Language: languageName.ToLowerInvariant(),
                analyzer.Analyze(content, language, cancellationToken)));
        }

        cancellationToken.ThrowIfCancellationRequested();

        var response = new AnalysisResponse(results);

        output.WriteResult(response, response.ToText(), settings.Format);
        return 0;
    }
}
