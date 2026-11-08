using CodeHealth.Analyzer;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace CodeHealth.Analyzer.Tests.Languages.CSharp;

public sealed class CSharpComplexityTests
{
    private static AnalysisResult Analyze(string source) => new TreeSitterCodeAnalyzer().Analyze(source, AnalysisLanguage.CSharp);
    private static AnalysisResult Body(string body) => Analyze("class C { int M(int x, bool a, bool b) { " + body + " } }");

    [Theory]
    [InlineData("return 0;", 1)]
    [InlineData("foreach(var (k,v) in xs) F(); return 0;", 2)]
    [InlineData("await foreach(var y in xs) F(); return 0;", 2)]
    [InlineData("if(a) F(); else F(); return 0;", 2)]
    [InlineData("for(;;) {} foreach(var y in xs) {} while(a) {} do {} while(b); return 0;", 5)]
    [InlineData("try {} catch(E e) when(a && b) {} catch {} finally {} return 0;", 4)]
    [InlineData("return a && b || a ? 1 : 2;", 4)]
    [InlineData("return x switch { 1 => 1, 2 => 2, _ => 0 };", 3)]
    [InlineData("return x switch { 1 or 2 => 1, > 3 and < 8 => 2, _ => 0 };", 5)]
    [InlineData("return x switch { _ when a => 1, _ => 0 };", 3)]
    [InlineData("switch(x) { case 1: case 2: break; default: break; } return 0;", 2)]
    [InlineData("switch(x) { case 1: default: break; } return 0;", 2)]
    [InlineData("switch(x) { default: case 1: break; case 2: break; } return 0;", 3)]
    [InlineData("switch(x) { case 1 when a || b: break; default: break; } return 0;", 4)]
    [InlineData("if(x is not null and > 0 or < -1) F(); return 0;", 4)]
    [InlineData("var z = a & b; var q = obj?.P ?? 1; q ??= 2; return 0;", 1)]
    public void Counts_documented_policy(string body, int expected)
    {
        var result = Body(body);
        result.HasErrors.ShouldBeFalse(result.SyntaxTree);
        result.MetricAvailability.Status.ShouldBe("supported");
        result.Functions.Single().Metrics["cyclomaticComplexity"].ShouldBe(expected);
        result.Functions.Single().Decisions.Count.ShouldBe(expected - 1);
    }

    [Fact]
    public void Discovers_functions_and_excludes_nested_decisions()
    {
        var result = Analyze("""
            namespace N;
            class C {
                C() : this(true ? 1 : 0) { if(a) F(); }
                C(int x) {}
                int M() { int L() => a ? 1 : 2; Func<int> f = () => a && b ? 1 : 2; return L(); }
                int M(int x) => x > 0 ? 1 : 2;
                int P { get { if(a) return 1; return 0; } set { while(a) F(); } }
                int Q => a ? 1 : 2;
                int this[int x] => a ? 1 : 2;
                int Auto { get; set; }
                abstract int Empty();
                void A() { Action f = delegate { if(a) F(); }; }
            }
            """);
        result.HasErrors.ShouldBeFalse(result.SyntaxTree);
        var functions = result.Functions;
        functions.Count.ShouldBe(12);
        functions.Single(f => f.Kind == "local-function").Name.ShouldBe("N.C.M.L");
        functions.Single(f => f.Kind == "lambda").Metrics["cyclomaticComplexity"].ShouldBe(3);
        functions.Single(f => f.Kind == "anonymous-method").Metrics["cyclomaticComplexity"].ShouldBe(2);
        functions.Where(f => f.Name == "N.C.M").Select(f => f.Metrics["cyclomaticComplexity"]).ShouldBe([1, 2]);
        functions.Where(f => f.Name == "N.C.C").Select(f => f.Metrics["cyclomaticComplexity"]).ShouldBe([3, 1]);
        functions.Single(f => f.Name == "N.C.P.get").Metrics["cyclomaticComplexity"].ShouldBe(2);
        functions.ShouldContain(f => f.Name == "N.C.this.get");
        functions.ShouldNotContain(f => f.Name.Contains("Auto") || f.Name.Contains("Empty"));
        functions.Where(f => f.Name == "N.C.M").Select(f => f.Start.Row).Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public void Top_level_statements_and_lambdas_are_separate()
    {
        var result = Analyze("if(a) F(); Func<int> f = () => b ? 1 : 2; int L() { while(a) F(); return 0; }");
        result.HasErrors.ShouldBeFalse();
        result.Functions.Count.ShouldBe(3);
        result.Functions.Single(f => f.Kind == "top-level").Metrics["cyclomaticComplexity"].ShouldBe(2);
        result.Functions.Single(f => f.Kind == "local-function").Metrics["cyclomaticComplexity"].ShouldBe(2);
        result.Functions.Single(f => f.Kind == "lambda").Metrics["cyclomaticComplexity"].ShouldBe(2);
    }

    [Fact]
    public void Threshold_and_configuration_are_independent_of_rendering()
    {
        var atTarget = Body("if(a) F(); if(b) G(); while(a) H(); for(;;) I(); return 0;");
        atTarget.Functions.Single().Metrics["cyclomaticComplexity"].ShouldBe(5);
        atTarget.Functions.Single().Findings.ShouldBeEmpty();
        var above = Body("if(a) F(); if(b) G(); while(a) H(); for(;;) I(); return a ? 1 : 2;");
        var finding = above.Functions.Single().Findings.Single();
        finding.RuleCode.ShouldBe("complexity.cyclomatic");
        finding.Value.ShouldBe(6);
        finding.Target.ShouldBe(5);
        finding.Suggestions.Single().Code.ShouldBe("refactoring.review-responsibilities");
        finding.Suggestions.Single().Message.ShouldContain("without reducing complexity");
        var options = new AnalyzerOptions { CyclomaticComplexityTarget = 1 };
        var analyzer = new TreeSitterCodeAnalyzer(options);
        options.CyclomaticComplexityTarget = 10; // Construction snapshots options.
        analyzer.Analyze("void M() { if(a) F(); }", AnalysisLanguage.CSharp).Functions.Single().Findings.ShouldNotBeEmpty();
        Should.Throw<ArgumentOutOfRangeException>(() => new TreeSitterCodeAnalyzer(new AnalyzerOptions { CyclomaticComplexityTarget = 0 }));
    }

    [Fact]
    public void Availability_distinguishes_empty_unsupported_and_damaged()
    {
        Analyze("class C {}").MetricAvailability.Status.ShouldBe("supported");
        Analyze("class C {}").Functions.ShouldBeEmpty();
        var unsupported = new TreeSitterCodeAnalyzer().Analyze("def f(): pass", AnalysisLanguage.Python);
        unsupported.MetricAvailability.Status.ShouldBe("unsupported");
        unsupported.Functions.ShouldBeEmpty();
        var damaged = Analyze("class C { int Bad() { return a ? ; } int Good() { if(a) F(); return 0; } }");
        damaged.MetricAvailability.Status.ShouldBe("incomplete");
        damaged.Functions.Single(f => f.Name == "C.Bad").Status.ShouldBe("incomplete");
        damaged.Functions.Single(f => f.Name == "C.Bad").Metrics.ShouldBeEmpty();
        damaged.Functions.Single(f => f.Name == "C.Good").Metrics["cyclomaticComplexity"].ShouldBe(2);
        Analyze("class C { !!! }").MetricAvailability.Status.ShouldBe("incomplete");
    }

    [Fact]
    public void Malformed_nested_units_are_not_presented_as_complete()
    {
        var result = Body("int L() { return a ? ; } return 0;");
        result.MetricAvailability.Status.ShouldBe("incomplete");
        result.Functions.ShouldAllBe(f => f.Status == "incomplete" && f.Metrics.Count == 0);
    }

    [Fact]
    public void Managed_positions_survive_disposal_and_use_utf16()
    {
        var source = "class C { string s = \"😀\"; int M() => a ? 1 : 2; }";
        var result = Analyze(source);
        Analyze("class Other {}");
        var function = result.Functions.Single();
        function.Start.Column.ShouldBe(source.IndexOf("int M", StringComparison.Ordinal));
        function.End.Column.ShouldBe(source.IndexOf("; }", StringComparison.Ordinal) + 1);
        function.Decisions.Single().Location.Start.Column.ShouldBe(source.IndexOf("a ?", StringComparison.Ordinal));
        function.Decisions.Single().Location.End.Column.ShouldBe(source.IndexOf("; }", StringComparison.Ordinal));
    }

    [Fact]
    public void Additional_executable_members_and_expression_accessors_are_discovered()
    {
        var result = Analyze("""
            namespace N {
                record C {
                    Func<int> field = () => a ? 1 : 2;
                    ~C() { if(a) F(); }
                    public static C operator +(C a, C b) => flag ? a : b;
                    public static implicit operator int(C c) => flag ? 1 : 2;
                    int P { get => flag ? 1 : 2; init { if(flag) F(); } }
                    event Action E { add { if(flag) F(); } remove { if(flag) G(); } }
                }
            }
            """);
        result.HasErrors.ShouldBeFalse(result.SyntaxTree);
        result.Functions.Count.ShouldBe(8);
        result.Functions.ShouldAllBe(f => f.Metrics["cyclomaticComplexity"] == 2);
        result.Functions.ShouldContain(f => f.Name == "N.C.operator +");
        result.Functions.ShouldContain(f => f.Name == "N.C.operator int");
        result.Functions.ShouldContain(f => f.Name == "N.C.E.add");
        result.Functions.ShouldContain(f => f.Name == "N.C.P.init");
    }

    [Fact]
    public void Lambda_returning_lambda_has_separate_baselines()
    {
        var result = Analyze("class C { Func<Func<int>> f = () => () => a ? 1 : 2; }");
        result.Functions.Select(f => f.Metrics["cyclomaticComplexity"]).ShouldBe([1, 2]);
    }

    [Fact]
    public void Missing_class_delimiter_preserves_recovered_healthy_functions()
    {
        var result = Analyze("class C { void Good() { if(a) F(); }");
        result.MetricAvailability.Status.ShouldBe("incomplete");
        result.Functions.Single().Status.ShouldBe("supported");
        result.Functions.Single().Metrics["cyclomaticComplexity"].ShouldBe(2);
    }

    [Fact]
    public void Csharp_analysis_honors_cancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Should.Throw<OperationCanceledException>(() => new TreeSitterCodeAnalyzer().Analyze(
            "class C { void M() { if(a) F(); } }", AnalysisLanguage.CSharp, cancellation.Token));
    }

    [Fact]
    public void Di_preserves_default_usage()
    {
        var registration = new ServiceCollection().AddCodeHealthAnalyzer().Single(d => d.ServiceType == typeof(ICodeAnalyzer));
        var analyzer = (ICodeAnalyzer)Activator.CreateInstance(registration.ImplementationType!)!;
        analyzer.Analyze("void M() {}", AnalysisLanguage.CSharp)
            .Functions.Single().Metrics["cyclomaticComplexity"].ShouldBe(1);
    }
}
