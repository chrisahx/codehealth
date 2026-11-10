using CodeHealth.Analyzer;
using CodeHealth.Analyzer.Metrics.Duplication;
using CodeHealth.Cli.Errors;
using CodeHealth.Cli.Input;
using CodeHealth.Cli.Output;
using ErrorOr;
using Spectre.Console.Cli;

namespace CodeHealth.Cli.Commands.Analyze;

public sealed class AnalyzeCommand(IInputResolver input, IResultWriter output, IInputFileSystem files,
    ICodeAnalyzer analyzer, IReferenceResolver references, DuplicationAnalyzer duplication) : AsyncCommand<AnalyzeSettings>
{
    public override async Task<int> ExecuteAsync(CommandContext context, AnalyzeSettings settings, CancellationToken cancellationToken)
    {
        if (!settings.HasValidFormat)
            return output.WriteErrors([CliErrors.Arguments("Output format must be 'text' or 'json'.")], settings.Format);

        // Match names only: Enum.TryParse would also accept numeric values and comma combinations.
        var languageName = Enum.GetNames<AnalysisLanguage>()
            .FirstOrDefault(name => string.Equals(name, settings.Language, StringComparison.OrdinalIgnoreCase));
        if (languageName is null)
            return output.WriteErrors([CliErrors.Arguments("Specify a supported --language. See analyze --help for available grammars.")], settings.Format);

        var language = Enum.Parse<AnalysisLanguage>(languageName);
        if (settings.CompareAgainst is not null && language != AnalysisLanguage.CSharp)
            return output.WriteErrors([CliErrors.Arguments("--compare-against currently supports only --language csharp.")], settings.Format);

        var sources = await input.ResolveAsync(new InputRequest(settings.Files, settings.FilesFrom), cancellationToken);
        if (sources.IsError)
            return output.WriteErrors(sources.Errors, settings.Format);

        IReadOnlyList<string> referencePaths = [];
        if (settings.CompareAgainst is not null)
        {
            var resolved = references.Resolve(settings.CompareAgainst, cancellationToken);
            if (resolved.IsError)
                return output.WriteErrors(resolved.Errors, settings.Format);
            referencePaths = resolved.Value;
        }

        var results = new List<SourceAnalysis>();
        var comparisons = new List<DuplicationInput>();
        var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var source in sources.Value)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = source is FileInputSource file ? file.Path : "stdin";
            if (source is FileInputSource)
            {
                var identity = CanonicalPath(target);
                if (identity.IsError)
                    return output.WriteErrors(identity.Errors, settings.Format);
                if (!seen.Add(identity.Value))
                    continue;
            }
            var content = source is StandardInputSource stdin
                ? ErrorOrFactory.From(stdin.Content) : await ReadAsync(target, cancellationToken);
            if (content.IsError)
                return output.WriteErrors(content.Errors, settings.Format);
            var analysis = analyzer.Analyze(content.Value, language, cancellationToken);
            results.Add(new SourceAnalysis(target, languageName.ToLowerInvariant(), analysis));
            comparisons.Add(new DuplicationInput(target, analysis));
        }

        foreach (var path in referencePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = CanonicalPath(path);
            if (identity.IsError)
                return output.WriteErrors(identity.Errors, settings.Format);
            if (!seen.Add(identity.Value))
                continue;
            var content = await ReadAsync(path, cancellationToken);
            if (content.IsError)
                return output.WriteErrors(content.Errors, settings.Format);
            comparisons.Add(new DuplicationInput(path, analyzer.Analyze(content.Value, language, cancellationToken), false));
        }

        var report = duplication.Compare(comparisons, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var targets = results.Select(result => result with
        {
            Analysis = DuplicationFindings.Apply(result.Source, result.Analysis, report, cancellationToken)
        }).ToArray();
        var response = new AnalysisResponse(targets, report);
        output.WriteResult(response, response.ToText(), settings.Format);
        return 0;
    }

    private async Task<ErrorOr<string>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            using var reader = files.OpenText(path);
            return await reader.ReadToEndAsync(cancellationToken).WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return exception is FileNotFoundException or DirectoryNotFoundException
                ? CliErrors.FileNotFound(path) : CliErrors.ReadFailure(path);
        }
    }

    private static ErrorOr<string> CanonicalPath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            return CliErrors.ReadFailure(path);
        }
    }
}
