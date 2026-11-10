using CodeHealth.Analyzer;
using Shouldly;

namespace CodeHealth.Analyzer.Tests.Metrics;

public sealed class FunctionLineCountGuidanceTests
{
    [Fact]
    public void All_three_metrics_can_warn_without_changing_existing_findings()
    {
        const string source = "void M(int a, int b, int c, int d) {\nif (ready) F();\nG();\n}";
        var analyzer = new TreeSitterCodeAnalyzer(new AnalyzerOptions
        {
            CyclomaticComplexityTarget = 1,
            FunctionLineCountTarget = 1
        });
        var function = analyzer.Analyze(source, AnalysisLanguage.CSharp).Functions.Single();
        function.Findings.Select(f => f.RuleCode).ShouldBe([
            "complexity.cyclomatic", "design.parameter-count", "maintainability.function-line-count"]);
        var finding = function.Findings.Last();
        finding.Value.ShouldBe(2);
        finding.Target.ShouldBe(1);
        finding.Location.End.ShouldBeSameAs(function.End);
        var suggestion = finding.Suggestions.Single();
        suggestion.Message.ShouldContain("consider extracting");
        suggestion.Message.ShouldContain("test affected behavior");
        analyzer.Analyze(source, AnalysisLanguage.CSharp).Functions.Single().Findings.Last()
            .Suggestions.Single().Message.ShouldBe(suggestion.Message);
    }
}
