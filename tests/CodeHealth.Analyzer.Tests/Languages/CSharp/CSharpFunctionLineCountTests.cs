using CodeHealth.Analyzer;
using Shouldly;

namespace CodeHealth.Analyzer.Tests.Languages.CSharp;

public sealed class CSharpFunctionLineCountTests
{
    private static AnalysisResult Analyze(string source) => new TreeSitterCodeAnalyzer().Analyze(source, AnalysisLanguage.CSharp);

    private static int Count(string source)
    {
        var result = Analyze(source);
        result.HasErrors.ShouldBeFalse(result.SyntaxTree);
        return result.Functions.Single().Metrics["functionLineCount"];
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(30)]
    [InlineData(31)]
    public void Counts_body_lines_and_warns_only_above_thirty(int count)
    {
        var body = string.Join("\n", Enumerable.Repeat("F();", count));
        var result = Analyze($"class C {{ void M()\n{{\n{body}\n}} }}");
        result.HasErrors.ShouldBeFalse(result.SyntaxTree);
        var function = result.Functions.Single();
        function.Metrics["functionLineCount"].ShouldBe(count);
        function.Metrics["cyclomaticComplexity"].ShouldBe(1);
        function.Metrics["parameterCount"].ShouldBe(0);
        function.Findings.Count.ShouldBe(count > 30 ? 1 : 0);
        if (count > 30)
        {
            var finding = function.Findings.Single();
            finding.RuleCode.ShouldBe("maintainability.function-line-count");
            finding.Severity.ShouldBe("warning");
            finding.Metric.ShouldBe("functionLineCount");
            finding.Value.ShouldBe(count);
            finding.Target.ShouldBe(30);
            finding.Location.Start.ShouldBeSameAs(function.Start);
            finding.Suggestions.Single().Code.ShouldBe("refactoring.review-function-responsibilities");
            finding.Suggestions.Single().Message.ShouldContain("do not compress formatting");
        }
    }

    [Theory]
    [InlineData("class C { void M() {} }", 0)]
    [InlineData("class C { void M() { /* comment */ } }", 0)]
    [InlineData("class C { void M() { F(); G(); } }", 1)]
    [InlineData("class C { int M() => 1; }", 1)]
    [InlineData("class C { int M()\n=>\n1\n; }", 1)]
    [InlineData("class C { int M() =>\n1 +\n2; }", 2)]
    [InlineData("class C { object f = x => x + 1; }", 1)]
    [InlineData("class C { object f = () => {}; }", 0)]
    [InlineData("class C { object f = delegate {}; }", 0)]
    [InlineData("class C { C()\n: base(\n1,\n2)\n{} }", 0)]
    [InlineData("class C { C() : base(1) => F(); }", 1)]
    [InlineData("class C { ~C() { F(); } }", 1)]
    [InlineData("class C { int P => 1; }", 1)]
    [InlineData("class C { int P { get { return 1; } } }", 1)]
    [InlineData("class C { int this[int i] => i; }", 1)]
    [InlineData("class C { public static C operator +(C a, C b) => a; }", 1)]
    [InlineData("class C { public static implicit operator int(C c) => 0; }", 1)]
    public void Measures_existing_function_kinds_and_excludes_declaration_delimiters(string source, int expected) =>
        Count(source).ShouldBe(expected);

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Excludes_signatures_attributes_blank_lines_and_comment_only_lines(string newline)
    {
        const string source = """
            class C
            {
                [A]
                int M(
                    int a,
                    int b)
                {
                    // comment

                    /* multiline
                       comment */
                    var x = a; // trailing comment
                    /* before */ return x + b; /* after */
                }
            }
            """;
        Count(source.Replace("\r\n", "\n").Replace("\n", newline)).ShouldBe(2);
    }

    [Fact]
    public void Counts_nested_block_braces_and_multiline_expressions()
    {
        Count("""
            void M()
            {
                if (ready)
                {
                    F(
                        1,
                        2);
                }
            }
            """).ShouldBe(6);
    }

    [Theory]
    [InlineData("var s = @\"a\n\nb\";", 3)]
    [InlineData("var s = $@\"a\n\n{value}\";", 3)]
    [InlineData("var s = \"\"\"\na\n\nb\n\"\"\";", 5)]
    [InlineData("var s = \"// not a comment\";\nF();", 2)]
    public void Counts_all_occupied_literal_rows_including_blank_content(string body, int expected) =>
        Count($"void M() {{\n{body}\n}}").ShouldBe(expected);

    [Fact]
    public void Includes_nested_functions_in_parent_length_but_measures_their_bodies_separately()
    {
        var result = Analyze("""
            void M()
            {
                int L(int x)
                {
                    return x;
                }
                var f = () =>
                {
                    F();
                };
                L(1);
            }
            """);
        result.HasErrors.ShouldBeFalse(result.SyntaxTree);
        result.Functions.Select(f => f.Metrics["functionLineCount"]).ShouldBe([9, 1, 1]);
        result.Functions.ShouldAllBe(f => f.Metrics["cyclomaticComplexity"] == 1);
    }

    [Fact]
    public void Top_level_statements_exclude_standalone_local_function_declarations()
    {
        var result = Analyze("F();\n// comment\nG();\nvoid L() { H(); }");
        result.HasErrors.ShouldBeFalse(result.SyntaxTree);
        result.Functions.Single(f => f.Kind == "top-level").Metrics["functionLineCount"].ShouldBe(2);
        result.Functions.Single(f => f.Kind == "local-function").Metrics["functionLineCount"].ShouldBe(1);
        Analyze("class C { abstract void M(); int P { get; set; } }").Functions.ShouldBeEmpty();
    }

    [Fact]
    public void Configuration_is_validated_and_snapshotted()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TreeSitterCodeAnalyzer(new AnalyzerOptions { FunctionLineCountTarget = -1 }));
        var options = new AnalyzerOptions { FunctionLineCountTarget = 0 };
        var analyzer = new TreeSitterCodeAnalyzer(options);
        options.FunctionLineCountTarget = 10;
        analyzer.Analyze("void M() { F(); }", AnalysisLanguage.CSharp).Functions.Single().Findings.Single().Target.ShouldBe(0);
        analyzer.Analyze("void M() {}", AnalysisLanguage.CSharp).Functions.Single().Findings.ShouldBeEmpty();
        new TreeSitterCodeAnalyzer(new AnalyzerOptions { FunctionLineCountTarget = 31 })
            .Analyze("void M() {\n" + string.Join("\n", Enumerable.Repeat("F();", 31)) + "\n}", AnalysisLanguage.CSharp)
            .Functions.Single().Findings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("class C {}", AnalysisLanguage.CSharp, "supported")]
    [InlineData("def f(): pass", AnalysisLanguage.Python, "unsupported")]
    [InlineData("class C { int Bad() => a ? ; int Good() => 1; }", AnalysisLanguage.CSharp, "incomplete")]
    public void Availability_and_syntax_recovery_do_not_guess_zero(string source, AnalysisLanguage language, string status)
    {
        var result = new TreeSitterCodeAnalyzer().Analyze(source, language);
        var availability = result.MetricAvailabilities.Single(a => a.Metric == "functionLineCount");
        availability.Status.ShouldBe(status);
        availability.Policy.ShouldBe("csharp-function-line-count-v1");
        result.MetricAvailability.Metric.ShouldBe("cyclomaticComplexity");
        if (status == "incomplete")
        {
            var bad = result.Functions.Single(f => f.Name == "C.Bad");
            bad.Metrics.ShouldBeEmpty();
            bad.Findings.ShouldBeEmpty();
            bad.MetricAvailabilities!.Single(a => a.Metric == "functionLineCount").Status.ShouldBe("incomplete");
            var good = result.Functions.Single(f => f.Name == "C.Good");
            good.Metrics["functionLineCount"].ShouldBe(1);
            good.MetricAvailabilities!.Single(a => a.Metric == "functionLineCount").Status.ShouldBe("supported");
        }
        else
            result.Functions.ShouldBeEmpty();
    }

    [Fact]
    public void Honors_pre_cancelled_analysis()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Should.Throw<OperationCanceledException>(() => new TreeSitterCodeAnalyzer()
            .Analyze("void M() { F(); }", AnalysisLanguage.CSharp, cancellation.Token));
    }
}
