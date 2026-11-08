using System.Text;
using CodeHealth.Analyzer;

namespace CodeHealth.Cli.Output;

public sealed record SourceAnalysis(string Source, string Language, AnalysisResult Analysis);

public sealed record AnalysisResponse(IReadOnlyList<SourceAnalysis> Results)
{
    public int SchemaVersion => 1;

    public string ToText()
    {
        var text = new StringBuilder();
        foreach (var result in Results)
        {
            text.AppendLine($"{result.Source} ({result.Language}) — syntax errors: {result.Analysis.HasErrors}");
            text.AppendLine(result.Analysis.SyntaxTree);
            foreach (var diagnostic in result.Analysis.Diagnostics)
                text.AppendLine($"  {(diagnostic.IsMissing ? "MISSING" : "ERROR")} {diagnostic.NodeType} at {diagnostic.Start.Row}:{diagnostic.Start.Column}-{diagnostic.End.Row}:{diagnostic.End.Column} (zero-based UTF-16)");
        }
        return text.ToString().TrimEnd();
    }
}
