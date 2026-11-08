namespace CodeHealth.Analyzer.Metrics.CyclomaticComplexity;

internal static class CyclomaticComplexityGuidance
{
    internal static IReadOnlyList<MetricFinding> Create(int value, int target, SourceRange range,
        IReadOnlyList<RefactoringSuggestion> patterns)
    {
        if (value <= target)
            return Array.Empty<MetricFinding>();
        var suggestions = patterns.Count > 0 ? patterns : new[]
        {
            new RefactoringSuggestion("refactoring.review-responsibilities",
                "Review whether decisions represent separate responsibilities; extract meaningful units only where appropriate, preserve behavior, and test affected paths. Guard clauses or named predicates may improve readability without reducing complexity.")
        };
        return new[]
        {
            new MetricFinding("complexity.cyclomatic", "warning",
                $"Cyclomatic complexity is {value}; the target is {target} or below.",
                range, suggestions, "cyclomaticComplexity", value, target)
        };
    }
}
