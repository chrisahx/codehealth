namespace CodeHealth.Analyzer.Metrics.Duplication;

/// <summary>Projects cross-source duplication evidence into target findings without mutating input snapshots.</summary>
public static class DuplicationFindings
{
    /// <summary>
    /// Returns a target snapshot with one warning per duplicate occurrence, attached to its
    /// innermost containing function (or the source when no function contains it).
    /// Reapplying replaces duplication findings, preserving all other measurements and findings.
    /// Sources not listed as targets in the report are returned unchanged.
    /// </summary>
    public static AnalysisResult Apply(string source, AnalysisResult analysis, DuplicationReport report,
        CancellationToken cancellationToken = default)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));
        if (analysis is null)
            throw new ArgumentNullException(nameof(analysis));
        if (report is null)
            throw new ArgumentNullException(nameof(report));
        cancellationToken.ThrowIfCancellationRequested();
        if (!report.Targets.Any(t => t.Source == source))
            return analysis;

        var hasOccurrences = report.Groups.Any(g => g.Occurrences.Any(o => o.IsTarget && o.Source == source));
        var hasPreviousFindings = analysis.Findings.Any(IsDuplication)
            || analysis.Functions.Any(f => f.Findings.Any(IsDuplication));
        if (!hasOccurrences && !hasPreviousFindings)
            return analysis;

        var sourceFindings = WithoutDuplication(analysis.Findings);
        var functionFindings = analysis.Functions.Select(f => WithoutDuplication(f.Findings)).ToArray();
        foreach (var group in report.Groups)
        {
            foreach (var occurrence in group.Occurrences)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!occurrence.IsTarget || occurrence.Source != source)
                    continue;
                var owner = -1;
                for (var index = 0; index < analysis.Functions.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var function = analysis.Functions[index];
                    if (Compare(function.Start, occurrence.Start) > 0 || Compare(occurrence.End, function.End) > 0)
                        continue;
                    if (owner < 0 || Contains(analysis.Functions[owner], function))
                        owner = index;
                }
                var location = new SourceRange(occurrence.Start, occurrence.End);
                var finding = new MetricFinding(group.RuleCode, group.Severity,
                    $"This code duplicates {group.TokenCount} tokens in group {group.Id}; see the group for all matching locations.",
                    location, new[] { new RefactoringSuggestion("duplication.review-shared-behavior", group.Suggestion, location) },
                    metric: "duplication", value: group.TokenCount, groupId: group.Id);
                if (owner >= 0)
                    functionFindings[owner].Add(finding);
                else
                    sourceFindings.Add(finding);
            }
        }

        var functions = new List<FunctionAnalysis>();
        for (var index = 0; index < analysis.Functions.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var function = analysis.Functions[index];
            functions.Add(new FunctionAnalysis(function.Name, function.Kind, new SourceRange(function.Start, function.End),
                function.Metrics, function.Decisions, functionFindings[index].AsReadOnly(), function.Explanation,
                function.MetricAvailabilities));
        }
        return new AnalysisResult(analysis.SyntaxTree, analysis.HasErrors, analysis.Diagnostics,
            analysis.MetricAvailability, functions.AsReadOnly(), analysis.MetricAvailabilities, sourceFindings.AsReadOnly())
        {
            DuplicationSnapshot = analysis.DuplicationSnapshot
        };
    }

    private static List<MetricFinding> WithoutDuplication(IEnumerable<MetricFinding> findings) =>
        findings.Where(f => !IsDuplication(f)).ToList();

    private static bool IsDuplication(MetricFinding finding) => finding.RuleCode == "maintainability.duplication";

    private static bool Contains(FunctionAnalysis outer, FunctionAnalysis inner) =>
        Compare(outer.Start, inner.Start) <= 0 && Compare(inner.End, outer.End) <= 0;

    private static int Compare(SourcePosition left, SourcePosition right) =>
        left.Row != right.Row ? left.Row.CompareTo(right.Row) : left.Column.CompareTo(right.Column);
}
