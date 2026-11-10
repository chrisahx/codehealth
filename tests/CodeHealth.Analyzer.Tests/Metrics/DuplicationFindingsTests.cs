using CodeHealth.Analyzer.Metrics.Duplication;
using Shouldly;

namespace CodeHealth.Analyzer.Tests.Metrics;

public sealed class DuplicationFindingsTests
{
    private const string Body = "sink.Write(value);";
    private readonly TreeSitterCodeAnalyzer analyzer = new();
    private readonly DuplicationAnalyzer matcher = new(new DuplicationOptions { MinimumTokens = 5, MinimumCodeLines = 1 });

    [Fact]
    public void Both_target_functions_get_findings_linking_the_shared_group_without_mutating_inputs()
    {
        var original = analyzer.Analyze($"class C {{ void A() {{ {Body} }} void B() {{ {Body} }} }}", AnalysisLanguage.CSharp);
        var report = matcher.Compare([new DuplicationInput("target.cs", original)]);
        var enriched = DuplicationFindings.Apply("target.cs", original, report);

        var group = report.Groups.ShouldHaveSingleItem();
        foreach (var function in enriched.Functions)
        {
            var finding = function.Findings.ShouldHaveSingleItem();
            finding.RuleCode.ShouldBe("maintainability.duplication");
            finding.Severity.ShouldBe("warning");
            finding.Metric.ShouldBe("duplication");
            finding.GroupId.ShouldBe(group.Id);
            finding.Value.ShouldBe(group.TokenCount);
            var occurrence = group.Occurrences.Single(o => o.Start.Column >= function.Start.Column && o.End.Column <= function.End.Column);
            finding.Location.Start.ShouldBe(occurrence.Start);
            finding.Location.End.ShouldBe(occurrence.End);
            finding.Suggestions.ShouldHaveSingleItem().Message.ShouldBe(group.Suggestion);
        }
        enriched.Findings.ShouldBeEmpty();
        original.Functions.ShouldAllBe(f => f.Findings.Count == 0);
        enriched.SyntaxTree.ShouldBe(original.SyntaxTree);
        enriched.MetricAvailabilities.ShouldBe(original.MetricAvailabilities);
        matcher.Compare([new DuplicationInput("target.cs", enriched)]).Groups.Count.ShouldBe(1);
    }

    [Fact]
    public void References_receive_no_findings_and_existing_metric_warnings_are_preserved()
    {
        var target = analyzer.Analyze($"class C {{ void A(int a, int b, int c, int d) {{ {Body} }} }}", AnalysisLanguage.CSharp);
        var reference = analyzer.Analyze($"class C {{ void B() {{ {Body} }} }}", AnalysisLanguage.CSharp);
        var report = matcher.Compare([new DuplicationInput("target", target), new DuplicationInput("reference", reference, false)]);
        var enriched = DuplicationFindings.Apply("target", target, report);
        enriched.Functions[0].Findings.Select(f => f.RuleCode).ShouldBe(["design.parameter-count", "maintainability.duplication"]);
        enriched.Functions[0].Metrics.ShouldBe(target.Functions[0].Metrics);
        enriched.Functions[0].Decisions.ShouldBe(target.Functions[0].Decisions);
        DuplicationFindings.Apply("reference", reference, report).ShouldBeSameAs(reference);
        reference.Functions[0].Findings.ShouldBeEmpty();
    }

    [Fact]
    public void Nested_occurrences_attach_only_to_the_innermost_function()
    {
        var target = analyzer.Analyze($"class C {{ void Outer() {{ void Inner() {{ {Body} }} }} }}", AnalysisLanguage.CSharp);
        var reference = analyzer.Analyze($"class C {{ void Other() {{ {Body} }} }}", AnalysisLanguage.CSharp);
        var report = matcher.Compare([new DuplicationInput("target", target), new DuplicationInput("ref", reference, false)]);
        var enriched = DuplicationFindings.Apply("target", target, report);
        enriched.Functions.Single(f => f.Name.EndsWith("Outer", StringComparison.Ordinal)).Findings.ShouldBeEmpty();
        enriched.Functions.Single(f => f.Name.EndsWith("Inner", StringComparison.Ordinal)).Findings.ShouldHaveSingleItem();
    }

    [Fact]
    public void Multiple_occurrences_within_one_function_get_distinct_finding_locations()
    {
        var target = analyzer.Analyze($"class C {{ void A() {{ {Body} {Body} }} }}", AnalysisLanguage.CSharp);
        var report = matcher.Compare([new DuplicationInput("target", target)]);
        var findings = DuplicationFindings.Apply("target", target, report).Functions[0].Findings;
        findings.Count.ShouldBe(2);
        findings.Select(f => f.GroupId).Distinct().ShouldHaveSingleItem();
        findings.Select(f => f.Location.Start.Column).Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public void Top_level_occurrences_have_findings_and_unowned_occurrences_fall_back_to_source()
    {
        var target = analyzer.Analyze(Body, AnalysisLanguage.CSharp);
        var reference = analyzer.Analyze($"class C {{ void A() {{ {Body} }} }}", AnalysisLanguage.CSharp);
        var report = matcher.Compare([new DuplicationInput("target", target), new DuplicationInput("ref", reference, false)]);
        DuplicationFindings.Apply("target", target, report).Functions.Single(f => f.Kind == "top-level").Findings.ShouldHaveSingleItem();

        var withoutFunctions = new AnalysisResult(target.SyntaxTree, false, target.Diagnostics, target.MetricAvailability, [], target.MetricAvailabilities);
        var fallback = DuplicationFindings.Apply("target", withoutFunctions, report);
        fallback.Findings.ShouldHaveSingleItem().GroupId.ShouldBe(report.Groups[0].Id);
        fallback.Functions.ShouldBeEmpty();
    }

    [Fact]
    public void Reapplying_is_idempotent_and_a_new_comparison_removes_stale_duplication_findings()
    {
        var target = analyzer.Analyze($"class C {{ void A() {{ {Body} }} }}", AnalysisLanguage.CSharp);
        var report = matcher.Compare([new DuplicationInput("target", target), new DuplicationInput("ref", target, false)]);
        var first = DuplicationFindings.Apply("target", target, report);
        var second = DuplicationFindings.Apply("target", first, report);
        second.Functions[0].Findings.ShouldHaveSingleItem();
        var noMatches = matcher.Compare([new DuplicationInput("target", second)]);
        DuplicationFindings.Apply("target", second, noMatches).Functions[0].Findings.ShouldBeEmpty();
        first.Functions[0].Findings.ShouldHaveSingleItem();
    }

    [Fact]
    public void No_matches_leave_snapshots_unchanged_and_cancellation_is_propagated()
    {
        var target = analyzer.Analyze("class C {}", AnalysisLanguage.CSharp);
        var report = matcher.Compare([new DuplicationInput("target", target)]);
        DuplicationFindings.Apply("target", target, report).ShouldBeSameAs(target);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Should.Throw<OperationCanceledException>(() => DuplicationFindings.Apply("target", target, report, cancellation.Token));
    }
}
