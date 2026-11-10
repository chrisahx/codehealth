namespace CodeHealth.Analyzer.Metrics.ParameterCount;

internal static class ParameterCountGuidance
{
    internal static IReadOnlyList<MetricFinding> Create(int value, int target, SourceRange range, string kind)
    {
        if (value <= target)
            return Array.Empty<MetricFinding>();
        var suggestions = new List<RefactoringSuggestion>
        {
            new("refactoring.review-parameter-responsibilities",
                "Review whether this function has multiple responsibilities; separate meaningful operations only where appropriate and test affected behavior."),
            new("refactoring.consider-parameter-object",
                "If related inputs represent a cohesive domain concept, consider a parameter object. Avoid unrelated options bags or hiding inputs in mutable shared state."),
            new("refactoring.review-derived-inputs",
                "Review whether any inputs can be derived from existing inputs without introducing hidden dependencies or changing behavior.")
        };
        if (kind == "constructor")
            suggestions.Add(new RefactoringSuggestion("refactoring.review-constructor-dependencies",
                "Review whether the number of constructor dependencies indicates that the class has too many responsibilities; do not simply hide dependencies in a container."));
        return new[]
        {
            new MetricFinding("design.parameter-count", "warning",
                $"Parameter count is {value}; the target is {target} or below.",
                range, suggestions.AsReadOnly(), "parameterCount", value, target)
        };
    }
}
