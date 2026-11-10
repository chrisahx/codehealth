namespace CodeHealth.Analyzer.Metrics.FunctionLineCount;

internal static class FunctionLineCountGuidance
{
    internal static IReadOnlyList<MetricFinding> Create(int value, int target, SourceRange range)
    {
        if (value <= target)
            return Array.Empty<MetricFinding>();
        return new[]
        {
            new MetricFinding("maintainability.function-line-count", "warning",
                $"Function body line count is {value}; the target is {target} or below.",
                range, Array.AsReadOnly(new[]
                {
                    new RefactoringSuggestion("refactoring.review-function-responsibilities",
                        "Review whether this function has multiple responsibilities. If cohesive operations can be named meaningfully, consider extracting them and test affected behavior; do not compress formatting merely to reduce the count.")
                }), "functionLineCount", value, target)
        };
    }
}
