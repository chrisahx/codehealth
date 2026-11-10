using System.Diagnostics;
using CodeHealth.Analyzer.Metrics.Duplication;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace CodeHealth.Analyzer.Tests.Metrics;

public sealed class DuplicationAnalyzerTests
{
    private const string Body = """
        var total = price + tax;
        Validate(total);
        repository.Save(total);
        logger.Write(total);
        Notify(total);
        return total;
        """;

    private static DuplicationInput Input(string name, string body, bool target = true) =>
        new(name, new TreeSitterCodeAnalyzer().Analyze($"class C {{ int M() {{\n{body}\n}} }}", AnalysisLanguage.CSharp), target);

    private static DuplicationAnalyzer Matcher(int tokens = 10, int lines = 5) =>
        new(new DuplicationOptions { MinimumTokens = tokens, MinimumCodeLines = lines });

    [Fact]
    public void Formatting_comments_and_signatures_do_not_affect_matches()
    {
        var first = Input("a", Body);
        var second = Input("b", Body.Replace("Validate(total);", "// comment\nValidate ( total ) ;"), false);
        var report = Matcher().Compare([first, second]);
        report.Availability.Status.ShouldBe("supported");
        var group = report.Groups.ShouldHaveSingleItem();
        group.Occurrences.Count.ShouldBe(2);
        group.Occurrences[0].Start.Row.ShouldBe(1);
        group.Occurrences[0].End.Row.ShouldBe(6);
        group.Occurrences[0].IsTarget.ShouldBeTrue();
        group.Occurrences[1].IsTarget.ShouldBeFalse();
        var target = report.Targets.ShouldHaveSingleItem();
        target.EligibleLines.ShouldBe(6);
        target.DuplicatedLines.ShouldBe(6);
        target.Percentage.ShouldBe(100);
    }

    [Theory]
    [InlineData("total", "amount")]
    [InlineData("tax", "discount")]
    public void Renamed_code_does_not_qualify_as_an_exact_body_match(string original, string replacement)
    {
        var report = Matcher(tokens: 35).Compare([Input("a", Body), Input("b", Body.Replace(original, replacement))]);
        report.Groups.ShouldBeEmpty();
    }

    [Fact]
    public void Literals_and_operators_remain_significant()
    {
        Matcher(5, 1).Compare([Input("a", "return 1 + 2;"), Input("b", "return 1 - 2;")]).Groups.ShouldBeEmpty();
        Matcher(5, 1).Compare([Input("a", "return 1 + 2;"), Input("b", "return 1 + 3;")]).Groups.ShouldBeEmpty();
        Matcher(5, 1).Compare([Input("a", "return \"a b\" + x;"), Input("b", "return \"ab\" + x;")]).Groups.ShouldBeEmpty();
    }

    [Fact]
    public void Default_thresholds_require_fifty_tokens_and_five_lines()
    {
        var body = string.Join("\n", Enumerable.Range(0, 5).Select(i => $"await sink.Write(item{i}, value{i});"));
        var report = new DuplicationAnalyzer().Compare([Input("a", body), Input("b", body)]);
        report.Groups.ShouldHaveSingleItem().TokenCount.ShouldBe(50);
        new DuplicationAnalyzer().Compare([Input("a", body.Replace("\n", " ")), Input("b", body)]).Groups.ShouldBeEmpty();
        new DuplicationAnalyzer().Compare([Input("a", body.Replace(", value4", "")), Input("b", body.Replace(", value4", ""))]).Groups.ShouldBeEmpty();
    }

    [Fact]
    public void Within_function_and_between_functions_are_detected_without_self_matches()
    {
        Matcher().Compare([Input("a", Body)]).Groups.ShouldBeEmpty();
        var report = Matcher().Compare([Input("a", Body + "\n" + Body)]);
        report.Groups.ShouldHaveSingleItem().Occurrences.Count.ShouldBe(2);
        report.Targets[0].DuplicatedLines.ShouldBe(12);

        var analysis = new TreeSitterCodeAnalyzer().Analyze($"class C {{ int A() {{ {Body} }} int B() {{ {Body} }} }}", AnalysisLanguage.CSharp);
        Matcher().Compare([new DuplicationInput("a", analysis)]).Groups.ShouldHaveSingleItem().Occurrences.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    public void Same_segment_periodic_sequences_include_trailing_partial_repetitions(int trailingStatements)
    {
        var statements = Enumerable.Range(0, 6).Select(i => $"await sink.Write(item{i}, value{i});").ToArray();
        var body = string.Join("\n", statements.Concat(statements).Concat(statements.Take(trailingStatements)));
        var report = new DuplicationAnalyzer().Compare([Input("target", body)]);

        report.Availability.Status.ShouldBe("supported");
        var summary = report.Targets.ShouldHaveSingleItem();
        summary.EligibleLines.ShouldBe(12 + trailingStatements);
        summary.DuplicatedLines.ShouldBe(12 + trailingStatements);
        summary.Percentage.ShouldBe(100);
        foreach (var group in report.Groups)
        {
            group.TokenCount.ShouldBeGreaterThanOrEqualTo(50);
            var occurrences = group.Occurrences.OrderBy(o => o.Start.Row).ThenBy(o => o.Start.Column).ToArray();
            for (var i = 1; i < occurrences.Length; i++)
            {
                var previousEnd = occurrences[i - 1].End;
                var nextStart = occurrences[i].Start;
                (previousEnd.Row < nextStart.Row
                    || previousEnd.Row == nextStart.Row && previousEnd.Column <= nextStart.Column).ShouldBeTrue();
            }
        }
    }

    [Fact]
    public void Shifted_same_segment_matches_can_qualify_when_the_first_match_fails_the_line_threshold()
    {
        var statements = Enumerable.Range(0, 6).Select(i => $"await sink.Write(item{i}, value{i});").ToArray();
        var body = string.Join(" ", statements) + "\n" + string.Join("\n", statements.Concat(statements.Take(5)));
        var report = new DuplicationAnalyzer().Compare([Input("target", body)]);

        report.Availability.Status.ShouldBe("supported");
        report.Groups.ShouldNotBeEmpty();
        report.Groups.ShouldContain(g => g.TokenCount == 60);
        report.Targets[0].DuplicatedLines.ShouldNotBeNull().ShouldBeGreaterThan(0);
        foreach (var group in report.Groups)
            group.Occurrences.ShouldAllBe(o => o.End.Row - o.Start.Row + 1 >= 5);
    }

    [Fact]
    public void References_only_supply_comparisons_not_targets_or_unrelated_findings()
    {
        var report = Matcher().Compare([Input("target", "return 0;"), Input("ref1", Body, false), Input("ref2", Body, false)]);
        report.Groups.ShouldBeEmpty();
        report.Targets.ShouldHaveSingleItem().Source.ShouldBe("target");
    }

    [Fact]
    public void Three_copies_form_one_group_and_line_counts_are_unique()
    {
        var report = Matcher().Compare([Input("a", Body), Input("b", Body), Input("c", Body, false)]);
        report.Groups.ShouldHaveSingleItem().Occurrences.Count.ShouldBe(3);
        report.Targets.Count.ShouldBe(2);
        report.Targets.ShouldAllBe(t => t.DuplicatedLines == 6 && t.Percentage == 100);
    }

    [Fact]
    public void Nested_functions_are_not_double_counted_or_bridged()
    {
        var nested = $"void Local() {{\n{Body}\n}}";
        var report = Matcher().Compare([Input("a", nested), Input("b", Body, false)]);
        report.Groups.ShouldHaveSingleItem().Occurrences.Count.ShouldBe(2);
        report.Targets[0].EligibleLines.ShouldBe(6);

        var split = "A();\nB();\nvoid Local() {}\nC();\nD();";
        Matcher(12, 4).Compare([Input("a", split), Input("b", "A();\nB();\nC();\nD();")]).Groups.ShouldBeEmpty();
    }

    [Fact]
    public void Blank_and_comment_only_lines_are_not_in_the_denominator()
    {
        var report = Matcher().Compare([Input("a", Body.Replace("Validate(total);", "\n// comment\nValidate(total);\n")), Input("b", Body)]);
        report.Targets.ShouldAllBe(t => t.EligibleLines == 6 && t.DuplicatedLines == 6);
    }

    [Fact]
    public void Damaged_regions_are_skipped_and_reference_damage_limits_coverage()
    {
        var broken = new TreeSitterCodeAnalyzer().Analyze($"class C {{ int Bad() => a ? ; int Good() {{ {Body} }} }}", AnalysisLanguage.CSharp);
        var report = Matcher().Compare([Input("a", Body), new DuplicationInput("b", broken, false)]);
        report.Availability.Status.ShouldBe("incomplete");
        report.Targets[0].Availability.Status.ShouldBe("incomplete");
        report.Groups.ShouldHaveSingleItem();
    }

    [Fact]
    public void Unsupported_and_absent_snapshots_never_report_guessed_zero()
    {
        var python = new TreeSitterCodeAnalyzer().Analyze("pass", AnalysisLanguage.Python);
        var report = Matcher().Compare([new DuplicationInput("a", python)]);
        report.Availability.Status.ShouldBe("unsupported");
        report.Targets[0].EligibleLines.ShouldBeNull();
        report.Targets[0].DuplicatedLines.ShouldBeNull();
        report.Targets[0].Percentage.ShouldBeNull();
        Matcher().Compare([new DuplicationInput("custom", new AnalysisResult("tree", false, []))])
            .Availability.Status.ShouldBe("unsupported");
        Matcher().Compare([Input("empty", "")]).Targets[0].Percentage.ShouldBeNull();
    }

    [Fact]
    public void Coordinates_are_zero_based_utf16_with_exclusive_ends()
    {
        var report = Matcher(4, 1).Compare([Input("a", "Print(\"😀\");"), Input("b", "Print(\"😀\");")]);
        var occurrence = report.Groups.ShouldHaveSingleItem().Occurrences[0];
        occurrence.Start.Row.ShouldBe(1);
        occurrence.Start.Column.ShouldBe(0);
        occurrence.End.Row.ShouldBe(1);
        occurrence.End.Column.ShouldBe(12);
    }

    [Fact]
    public void Top_level_and_expression_bodies_are_eligible_but_signatures_are_not()
    {
        var analyzer = new TreeSitterCodeAnalyzer();
        var report = Matcher().Compare([new DuplicationInput("a", analyzer.Analyze(Body, AnalysisLanguage.CSharp)), Input("b", Body)]);
        report.Groups.ShouldHaveSingleItem();
        var expression = analyzer.Analyze("class C { int A() => x + y; int B() => x + y; }", AnalysisLanguage.CSharp);
        Matcher(3, 1).Compare([new DuplicationInput("a", expression)]).Groups.ShouldHaveSingleItem().TokenCount.ShouldBe(3);
        var declarations = analyzer.Analyze("interface I { int A(int x); int B(int x); }", AnalysisLanguage.CSharp);
        Matcher(1, 1).Compare([new DuplicationInput("a", declarations)]).Groups.ShouldBeEmpty();
    }

    [Fact]
    public void Contained_groups_are_suppressed_and_partially_overlapping_groups_count_rows_once()
    {
        var prefix = "Start();\n";
        var suffix = "Finish();\n";
        var report = Matcher().Compare([Input("a", prefix + Body + "\n" + suffix), Input("b", prefix + Body + "\n" + suffix), Input("c", Body, false)]);
        // The shorter sequence remains useful because it adds a third occurrence.
        report.Groups.Count.ShouldBe(2);
        report.Targets.ShouldAllBe(t => t.DuplicatedLines == 8 && t.Percentage == 100);
        // With no third copy, all shifted windows are contained in one maximal group.
        Matcher().Compare([Input("a", Body), Input("b", Body)]).Groups.ShouldHaveSingleItem();
    }

    [Fact]
    public void Large_repetitive_inputs_stop_at_the_search_budget()
    {
        var matcher = new DuplicationAnalyzer(new DuplicationOptions
        {
            MinimumTokens = 10,
            MinimumCodeLines = 1,
            MaximumCandidateComparisons = 1000
        });
        var body = string.Concat(Enumerable.Repeat("sink.Write(value);\n", 2000));
        var report = matcher.Compare([Input("a", body), Input("b", body, false)]);
        report.Availability.Status.ShouldBe("incomplete");
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(500, true)]
    [InlineData(500, false)]
    public void Default_options_bound_repetitive_matching_work(int statements, bool identical)
    {
        var body = string.Join("\n", Enumerable.Range(0, statements)
            .Select(i => $"sink.Write({(identical ? "value" : $"value{i}")});"));
        var input = Input("target", body);
        var stopwatch = Stopwatch.StartNew();
        var report = new DuplicationAnalyzer().Compare([input]);
        stopwatch.Stop();
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
        report.Availability.Status.ShouldBe(identical ? "incomplete" : "supported");
        if (identical)
        {
            report.Availability.Explanation!.ShouldContain("work limit");
            report.Targets[0].Availability.Status.ShouldBe("incomplete");
        }
        else
            report.Groups.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(100)]
    [InlineData(1000)]
    public void Token_work_is_bounded_independently_of_candidate_count(int workLimit)
    {
        var options = new DuplicationOptions { MaximumMatchingWork = workLimit, MaximumCandidateComparisons = int.MaxValue };
        var matcher = new DuplicationAnalyzer(options);
        options.MaximumMatchingWork = int.MaxValue; // Constructor snapshots the limit.
        var body = string.Join("\n", Enumerable.Range(0, 100).Select(i => $"sink.Write(value{i});"));
        var report = matcher.Compare([Input("a", body), Input("b", body, false)]);
        report.Availability.Status.ShouldBe("incomplete");
        report.Availability.Explanation!.ShouldContain("work limit");
        report.Targets[0].Availability.Status.ShouldBe("incomplete");
    }

    [Fact]
    public void Search_budget_reports_incomplete_instead_of_claiming_a_complete_scan()
    {
        var matcher = new DuplicationAnalyzer(new DuplicationOptions { MinimumTokens = 4, MinimumCodeLines = 1, MaximumCandidateComparisons = 1 });
        var report = matcher.Compare([Input("a", string.Concat(Enumerable.Repeat("A();\n", 100)))]);
        report.Availability.Status.ShouldBe("incomplete");
        report.Availability.Explanation!.ShouldContain("limit");
    }

    [Fact]
    public void Results_are_deterministic_and_options_are_snapshotted()
    {
        var options = new DuplicationOptions { MinimumTokens = 10, MinimumCodeLines = 5 };
        var matcher = new DuplicationAnalyzer(options);
        options.MinimumTokens = 10000;
        var a = Input("a", Body);
        var b = Input("b", Body);
        var first = matcher.Compare([a, b]);
        var second = matcher.Compare([b, a]);
        first.Groups.ShouldHaveSingleItem().Id.ShouldBe(second.Groups[0].Id);
        first.Groups[0].Occurrences.Select(o => o.Source).ShouldBe(second.Groups[0].Occurrences.Select(o => o.Source));
    }

    [Fact]
    public void Cancellation_unique_identities_validation_and_di_are_supported()
    {
        var input = Input("a", Body);
        Should.Throw<ArgumentException>(() => Matcher().Compare([input, input]));
        Should.Throw<ArgumentOutOfRangeException>(() => new DuplicationAnalyzer(new DuplicationOptions { MinimumTokens = 0 }));
        Should.Throw<ArgumentOutOfRangeException>(() => new DuplicationAnalyzer(new DuplicationOptions { MaximumMatchingWork = 0 }));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Should.Throw<OperationCanceledException>(() => Matcher().Compare([input], cancelled.Token));
        var services = new ServiceCollection().AddCodeHealthAnalyzer().AddCodeHealthAnalyzer();
        services.Count(s => s.ServiceType == typeof(DuplicationAnalyzer)).ShouldBe(1);
    }
}
