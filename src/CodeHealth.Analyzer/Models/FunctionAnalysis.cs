namespace CodeHealth.Analyzer;

/// <summary>Availability is independent of whether any executable functions were found.</summary>
public sealed class MetricAvailability(string status, string? explanation = null,
    string metric = "cyclomaticComplexity", string policy = "csharp-syntax-v1")
{
    public string Metric { get; } = metric;
    public string Policy { get; } = policy;
    public string Status { get; } = status;
    public string? Explanation { get; } = explanation;
}

public sealed class SourceRange(SourcePosition start, SourcePosition end)
{
    public SourcePosition Start { get; } = start;
    public SourcePosition End { get; } = end;
}

public sealed class DecisionEvidence(string kind, SourceRange location)
{
    public string Kind { get; } = kind;
    public SourceRange Location { get; } = location;
}

public sealed class FunctionAnalysis(string name, string kind, SourceRange range,
    IReadOnlyDictionary<string, int> metrics, IReadOnlyList<DecisionEvidence> decisions,
    IReadOnlyList<MetricFinding> findings, string? explanation = null,
    IReadOnlyList<MetricAvailability>? metricAvailabilities = null)
{
    public string Name { get; } = name;
    public string Kind { get; } = kind;
    public SourcePosition Start { get; } = range.Start;
    public SourcePosition End { get; } = range.End;
    public string Status => Explanation is null ? "supported" : "incomplete";
    public string? Explanation { get; } = explanation;
    public IReadOnlyDictionary<string, int> Metrics { get; } = metrics;
    public IReadOnlyList<DecisionEvidence> Decisions { get; } = decisions;
    public IReadOnlyList<MetricFinding> Findings { get; } = findings;
    public IReadOnlyList<MetricAvailability>? MetricAvailabilities { get; } = metricAvailabilities;
}
