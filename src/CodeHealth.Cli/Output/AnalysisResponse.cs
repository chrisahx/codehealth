using System.Text;
using CodeHealth.Analyzer;

namespace CodeHealth.Cli.Output;

public sealed record SourceAnalysis(string Source, string Language, AnalysisResult Analysis);

public sealed record AnalysisResponse(IReadOnlyList<SourceAnalysis> Results, DuplicationReport? Duplication = null)
{
    public int SchemaVersion => 2;

    public string ToText()
    {
        var text = new StringBuilder();
        foreach (var result in Results)
        {
            text.AppendLine($"{result.Source} ({result.Language}) — syntax errors: {result.Analysis.HasErrors}");
            text.AppendLine(result.Analysis.SyntaxTree);
            foreach (var diagnostic in result.Analysis.Diagnostics)
                text.AppendLine($"  {(diagnostic.IsMissing ? "MISSING" : "ERROR")} {diagnostic.NodeType} at {diagnostic.Start.Row}:{diagnostic.Start.Column}-{diagnostic.End.Row}:{diagnostic.End.Column} (zero-based UTF-16)");
            foreach (var availability in result.Analysis.MetricAvailabilities)
            {
                var label = availability.Metric switch
                {
                    "parameterCount" => "Parameter count",
                    "functionLineCount" => "Function body line count",
                    "duplication" => "Duplication token coverage",
                    _ => "Cyclomatic complexity"
                };
                text.AppendLine($"{label}: {availability.Status}. {availability.Explanation}".TrimEnd());
            }
            foreach (var finding in result.Analysis.Findings)
                AppendFinding(text, finding);
            foreach (var function in result.Analysis.Functions)
            {
                var measurement = function.Metrics.TryGetValue("cyclomaticComplexity", out var value)
                    ? $"cyclomatic complexity {value}" : $"incomplete: {function.Explanation}";
                if (function.Metrics.TryGetValue("parameterCount", out var parameterCount))
                    measurement += $", parameter count {parameterCount}";
                else if (function.MetricAvailabilities?.FirstOrDefault(a => a.Metric == "parameterCount") is { } parameterAvailability)
                    measurement += $", parameter count {parameterAvailability.Status}: {parameterAvailability.Explanation}";
                if (function.Metrics.TryGetValue("functionLineCount", out var lineCount))
                    measurement += $", function body line count {lineCount}";
                else if (function.MetricAvailabilities?.FirstOrDefault(a => a.Metric == "functionLineCount") is { } lineAvailability)
                    measurement += $", function body line count {lineAvailability.Status}: {lineAvailability.Explanation}";
                text.AppendLine($"  {function.Name} ({function.Kind}) at {function.Start.Row}:{function.Start.Column}-{function.End.Row}:{function.End.Column} (zero-based UTF-16): {measurement}");
                foreach (var finding in function.Findings)
                    AppendFinding(text, finding);
            }
        }
        if (Duplication is not null)
        {
            text.AppendLine($"Duplication: {Duplication.Availability.Status}. {Duplication.Availability.Explanation}".TrimEnd());
            foreach (var target in Duplication.Targets)
            {
                var percentage = target.Percentage is { } value
                    ? value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%" : "unavailable";
                text.AppendLine($"  {target.Source}: {target.DuplicatedLines?.ToString() ?? "unavailable"} duplicated / {target.EligibleLines?.ToString() ?? "unavailable"} eligible code lines ({percentage}), {target.DuplicateGroupCount} groups; {target.Availability.Status}");
            }
            foreach (var group in Duplication.Groups)
            {
                text.AppendLine($"  Duplicate group {group.Id}: {group.TokenCount} matching tokens");
                foreach (var occurrence in group.Occurrences)
                    text.AppendLine($"    {(occurrence.IsTarget ? "target" : "reference")} {occurrence.Source} at {occurrence.Start.Row}:{occurrence.Start.Column}-{occurrence.End.Row}:{occurrence.End.Column} (zero-based UTF-16)");
            }
        }
        return text.ToString().TrimEnd();
    }

    private static void AppendFinding(StringBuilder text, MetricFinding finding)
    {
        text.AppendLine($"    {finding.Severity} {finding.RuleCode}: {finding.Message}");
        foreach (var suggestion in finding.Suggestions)
            text.AppendLine($"      {suggestion.Code}: {suggestion.Message}");
    }
}
