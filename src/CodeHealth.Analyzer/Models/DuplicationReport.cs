namespace CodeHealth.Analyzer;

/// <summary>A source snapshot participating as a target or comparison-only reference.</summary>
public sealed class DuplicationInput(string source, AnalysisResult analysis, bool isTarget = true)
{
    public string Source { get; } = source;
    public AnalysisResult Analysis { get; } = analysis;
    public bool IsTarget { get; } = isTarget;
}

public sealed class DuplicateOccurrence(string source, bool isTarget, SourceRange location)
{
    public string Source { get; } = source;
    public bool IsTarget { get; } = isTarget;
    public SourcePosition Start { get; } = location.Start;
    public SourcePosition End { get; } = location.End;
}

public sealed class DuplicateGroup(string id, int tokenCount, IReadOnlyList<DuplicateOccurrence> occurrences)
{
    public string Id { get; } = id;
    public int TokenCount { get; } = tokenCount;
    public IReadOnlyList<DuplicateOccurrence> Occurrences { get; } = occurrences;
    public string RuleCode => "maintainability.duplication";
    public string Severity => "warning";
    public string Suggestion => "Consider extracting shared behavior if these copies represent the same responsibility; verify behavior with tests.";
}

public sealed class DuplicationSummary(string source, MetricAvailability availability,
    int? eligibleLines, int? duplicatedLines, int duplicateGroupCount)
{
    public string Source { get; } = source;
    public MetricAvailability Availability { get; } = availability;
    public int? EligibleLines { get; } = eligibleLines;
    public int? DuplicatedLines { get; } = duplicatedLines;
    public int DuplicateGroupCount { get; } = duplicateGroupCount;
    public double? Percentage => EligibleLines > 0 ? 100.0 * DuplicatedLines / EligibleLines : null;
}

public sealed class DuplicationReport(MetricAvailability availability,
    IReadOnlyList<DuplicateGroup> groups, IReadOnlyList<DuplicationSummary> targets)
{
    public MetricAvailability Availability { get; } = availability;
    public IReadOnlyList<DuplicateGroup> Groups { get; } = groups;
    public IReadOnlyList<DuplicationSummary> Targets { get; } = targets;
}

/// <summary>Matching limits, snapshotted when constructing the analyzer.</summary>
public sealed class DuplicationOptions
{
    public int MinimumTokens { get; set; } = 50;
    public int MinimumCodeLines { get; set; } = 5;
    // Bound pathological repetitive inputs. Hitting this limit reports incomplete coverage.
    public int MaximumCandidateComparisons { get; set; } = 1_000_000;
    // Work units per matching/consolidation phase, including token scans and containment checks.
    public int MaximumMatchingWork { get; set; } = 1_000_000;
}

internal sealed class DuplicationToken(string kind, string text, SourcePosition start, SourcePosition end)
{
    internal string Kind { get; } = kind;
    internal string Text { get; } = text;
    internal SourcePosition Start { get; } = start;
    internal SourcePosition End { get; } = end;

    internal IEnumerable<int> Rows()
    {
        var last = End.Column == 0 ? End.Row - 1 : End.Row;
        for (var row = Start.Row; row <= last; row++)
            yield return row;
    }
}

internal sealed class DuplicationSnapshot(IReadOnlyList<IReadOnlyList<DuplicationToken>> segments)
{
    internal IReadOnlyList<IReadOnlyList<DuplicationToken>> Segments { get; } = segments;
}
