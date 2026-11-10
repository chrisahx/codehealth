using CodeHealth.Analyzer;
using Shouldly;

namespace CodeHealth.Analyzer.Tests.Languages.CSharp;

public sealed class CSharpParameterCountTests
{
    private static AnalysisResult Analyze(string source) => new TreeSitterCodeAnalyzer().Analyze(source, AnalysisLanguage.CSharp);

    [Theory]
    [InlineData("", 0)]
    [InlineData("int a", 1)]
    [InlineData("int a, int b", 2)]
    [InlineData("int a, int b, int c", 3)]
    [InlineData("int a, int b, int c, int d", 4)]
    [InlineData("int a, int b, int c, int d, int e", 5)]
    [InlineData("[A] ref int a, out int b, in int c, int d = 1, params object[] rest", 5)]
    [InlineData("(int x, int y) point, Dictionary<int, string> values", 2)]
    [InlineData("params C[] values", 1)]
    [InlineData("[A(1, 2)] int a = 1 + 2", 1)]
    [InlineData("this C self, int x", 2)]
    public void Counts_declared_parameters_and_warns_only_above_three(string parameters, int count)
    {
        var result = Analyze($"class C {{ void M<T, U>({parameters}) {{ }} }}");
        result.HasErrors.ShouldBeFalse(result.SyntaxTree);
        var function = result.Functions.Single();
        function.Metrics["parameterCount"].ShouldBe(count);
        function.Metrics["cyclomaticComplexity"].ShouldBe(1);
        function.Findings.Count.ShouldBe(count > 3 ? 1 : 0);
        if (count > 3)
        {
            var finding = function.Findings.Single();
            finding.RuleCode.ShouldBe("design.parameter-count");
            finding.Severity.ShouldBe("warning");
            finding.Metric.ShouldBe("parameterCount");
            finding.Value.ShouldBe(count);
            finding.Target.ShouldBe(3);
            finding.Location.Start.ShouldBeSameAs(function.Start);
            finding.Suggestions.Select(s => s.Code).ShouldBe([
                "refactoring.review-parameter-responsibilities", "refactoring.consider-parameter-object", "refactoring.review-derived-inputs"]);
        }
    }

    [Theory]
    [InlineData("x => x", 1)]
    [InlineData("() => 1", 0)]
    [InlineData("(x, y) => x", 2)]
    [InlineData("(int x, int y) => x", 2)]
    [InlineData("delegate() {}", 0)]
    [InlineData("delegate(int x, int y) {}", 2)]
    public void Measures_lambda_and_anonymous_method_signatures(string expression, int count)
    {
        var result = Analyze($"class C {{ object f = {expression}; }}");
        result.HasErrors.ShouldBeFalse(result.SyntaxTree);
        result.Functions.Single().Metrics["parameterCount"].ShouldBe(count);
    }

    [Fact]
    public void Omitted_anonymous_parameter_list_is_not_a_zero()
    {
        var function = Analyze("class C { Action f = delegate {}; }").Functions.Single();
        function.Status.ShouldBe("supported"); // Existing status still describes complexity recovery.
        function.Metrics.ContainsKey("parameterCount").ShouldBeFalse();
        function.Metrics["cyclomaticComplexity"].ShouldBe(1);
        var availability = function.MetricAvailabilities!.Single(a => a.Metric == "parameterCount");
        availability.Status.ShouldBe("unsupported");
        availability.Explanation.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void Discovers_existing_executable_units_without_including_nested_parameters()
    {
        var result = Analyze("""
            class C(int primary) {
                C(int a, int b) : this(a) {}
                ~C() {}
                public static C operator +(C a, C b) => a;
                public static implicit operator int(C c) => 0;
                void M(int a) { int L(int x, int y) => x; var f = (x, y, z) => x; L(1, 2); }
                int P { get { return 0; } set {} init {} }
                int Q => 0;
                int this[int x, int y] { get { return 0; } set {} }
                int Auto { get; set; }
                abstract void Empty(int a, int b, int c, int d);
            }
            """);
        result.HasErrors.ShouldBeFalse(result.SyntaxTree);
        result.Functions.Select(f => f.Metrics["parameterCount"]).ShouldBe([2, 0, 2, 1, 1, 2, 3, 0, 0, 0, 0, 0, 0]);
        result.Functions.ShouldNotContain(f => f.Name.Contains("Auto") || f.Name.Contains("Empty"));
        Analyze("F(1, 2, 3, 4); int L(int x) => x;").Functions.Select(f => f.Metrics["parameterCount"]).ShouldBe([0, 1]);
    }

    [Fact]
    public void Configuration_is_validated_and_snapshotted()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new TreeSitterCodeAnalyzer(new AnalyzerOptions { ParameterCountTarget = -1 }));
        var options = new AnalyzerOptions { ParameterCountTarget = 0 };
        var analyzer = new TreeSitterCodeAnalyzer(options);
        options.ParameterCountTarget = 10;
        analyzer.Analyze("void M(int x) {}", AnalysisLanguage.CSharp).Functions.Single().Findings.Single().Target.ShouldBe(0);
    }

    [Fact]
    public void A_higher_configured_target_suppresses_only_the_parameter_finding()
    {
        var analyzer = new TreeSitterCodeAnalyzer(new AnalyzerOptions { ParameterCountTarget = 4, CyclomaticComplexityTarget = 1 });
        var function = analyzer.Analyze("void M(int a, int b, int c, int d) { if(a) F(); }", AnalysisLanguage.CSharp).Functions.Single();
        function.Metrics["parameterCount"].ShouldBe(4);
        function.Findings.Single().RuleCode.ShouldBe("complexity.cyclomatic");
        new TreeSitterCodeAnalyzer(new AnalyzerOptions { ParameterCountTarget = 0 })
            .Analyze("void M() {}", AnalysisLanguage.CSharp).Functions.Single().Findings.ShouldBeEmpty();
    }

    [Fact]
    public void Both_metrics_can_warn_and_constructors_get_specific_guidance()
    {
        var function = Analyze("class C { C(int a, int b, int c, int d) { if(a) F(); if(b) F(); if(c) F(); if(d) F(); while(a) F(); } }").Functions.Single();
        function.Findings.Select(f => f.RuleCode).ShouldBe(["complexity.cyclomatic", "design.parameter-count"]);
        function.Findings.Last().Suggestions.ShouldContain(s => s.Code == "refactoring.review-constructor-dependencies");
    }

    [Theory]
    [InlineData("class C {}", AnalysisLanguage.CSharp, "supported")]
    [InlineData("def f(a, b): pass", AnalysisLanguage.Python, "unsupported")]
    [InlineData("class C { int Bad(int a) => a ? ; int Good(int a) => a; }", AnalysisLanguage.CSharp, "incomplete")]
    public void Availability_and_recovery_are_explicit(string source, AnalysisLanguage language, string status)
    {
        var result = new TreeSitterCodeAnalyzer().Analyze(source, language);
        var availability = result.MetricAvailabilities.Single(a => a.Metric == "parameterCount");
        availability.Status.ShouldBe(status);
        availability.Policy.ShouldBe("csharp-parameter-count-v1");
        if (status == "incomplete")
        {
            result.Functions.Single(f => f.Name == "C.Bad").Metrics.ShouldBeEmpty();
            result.Functions.Single(f => f.Name == "C.Bad").Findings.ShouldBeEmpty();
            result.Functions.Single(f => f.Name == "C.Good").Metrics["parameterCount"].ShouldBe(1);
        }
        else
            result.Functions.ShouldBeEmpty();
    }
}
