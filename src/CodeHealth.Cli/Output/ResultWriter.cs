using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CodeHealth.Analyzer;
using CodeHealth.Cli.Errors;
using CodeHealth.Cli.Infrastructure.Terminal;
using ErrorOr;
using Spectre.Console;

namespace CodeHealth.Cli.Output;

public sealed class ResultWriter(ITerminal terminal) : IResultWriter
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            // Keep the library's detailed availability API independent of the CLI schema.
            var excludedProperty = info.Type == typeof(AnalysisResult) ? "metricAvailability"
                : info.Type == typeof(FunctionAnalysis) ? "metricAvailabilities" : null;
            if (excludedProperty is not null
                && info.Properties.FirstOrDefault(p => p.Name == excludedProperty) is { } property)
                info.Properties.Remove(property);
        });
        return new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            TypeInfoResolver = resolver
        };
    }

    public void WriteResult<T>(T result, string text, OutputFormat format)
    {
        if (format == OutputFormat.Json)
            terminal.Output.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
        else
            TerminalConsole.Create(terminal.Output, terminal.IsOutputRedirected, terminal.NoColor)
                .MarkupLine(Markup.Escape(text));
    }

    public int WriteErrors(IReadOnlyList<Error> errors, OutputFormat format)
    {
        var response = ErrorResponse.From(errors);
        if (format == OutputFormat.Json)
            terminal.Error.WriteLine(JsonSerializer.Serialize(response, JsonOptions));
        else
        {
            var console = TerminalConsole.Create(terminal.Error, terminal.IsErrorRedirected, terminal.NoColor);
            foreach (var error in response.Errors)
            {
                console.MarkupLine($"[red]Error[/] {Markup.Escape(error.Code)}: {Markup.Escape(error.Message)}");
                if (error.Target is not null)
                    console.MarkupLine($"  Target: {Markup.Escape(error.Target)}");
                if (error.Hint is not null)
                    console.MarkupLine($"  Hint: {Markup.Escape(error.Hint)}");
            }
        }
        return ExitCodes.FromErrors(errors);
    }
}
