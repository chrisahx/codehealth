using CodeHealth.Analyzer;
using Shouldly;

namespace CodeHealth.Analyzer.Tests.Metrics;

public sealed class CyclomaticComplexityGuidanceTests
{
    private static FunctionAnalysis Measure(string body) => new TreeSitterCodeAnalyzer(
        new AnalyzerOptions { CyclomaticComplexityTarget = 1 })
        .Analyze("class C { int M(int x) { " + body + " } }", AnalysisLanguage.CSharp).Functions.Single();

    [Fact]
    public void Literal_mapping_pattern_is_conservative_and_deterministic()
    {
        const string source = "if(x == 1) return 10; if(x == 2) return 20; if(x == 3) return 30; return 0;";
        var suggestion = Measure(source).Findings.Single().Suggestions.Single();
        suggestion.Code.ShouldBe("refactoring.consider-lookup");
        suggestion.Message.ShouldContain("verifying equality");
        suggestion.Location.ShouldNotBeNull();
        Measure(source).Findings.Single().Suggestions.Single().Message.ShouldBe(suggestion.Message);
        Measure("if(x == 1) return F(); if(x == 2) return G(); if(x == 3) return H(); return 0;")
            .Findings.Single().Suggestions.Single().Code.ShouldBe("refactoring.review-responsibilities");
        Measure("if(x == 1) return 1; if(y == 2) return 2; if(z == 3) return 3; return 0;")
            .Findings.Single().Suggestions.Single().Code.ShouldBe("refactoring.review-responsibilities");
    }

    [Fact]
    public void Exact_repeated_bodies_suggest_conditional_consolidation_not_guaranteed_reduction()
    {
        var suggestion = Measure("if(x == 1) { F(); } if(x > 2) { F(); } return 0;")
            .Findings.Single().Suggestions.Single();
        suggestion.Code.ShouldBe("refactoring.consolidate-conditional");
        suggestion.Message.ShouldContain("execution count");
        Measure("if(x == 1) {} if(x > 2) {} return 0;")
            .Findings.Single().Suggestions.Single().Code.ShouldBe("refactoring.review-responsibilities");
        Measure("if(x == 1) { F(); } if(x > 2) { G(); } return 0;")
            .Findings.Single().Suggestions.Single().Code.ShouldBe("refactoring.review-responsibilities");
    }

    [Fact]
    public void Shared_models_do_not_require_numeric_metric_details()
    {
        var suggestion = new RefactoringSuggestion("refactoring.extract-responsibility", "Extract a meaningful responsibility.");
        var finding = new MetricFinding("example.non-numeric", "warning", "Review dependency.",
            new SourceRange(new SourcePosition(0, 0), new SourcePosition(1, 0)), [suggestion]);
        finding.Value.ShouldBeNull();
        finding.Target.ShouldBeNull();
        finding.Metric.ShouldBeNull();
        finding.Suggestions.Single().ShouldBeSameAs(suggestion);
    }
}
