using System.Text.Json;
using CodeHealth.Analyzer;
using CodeHealth.Cli.Output;
using Shouldly;

namespace CodeHealth.Cli.Tests.Output;

public sealed class ComplexityOutputTests
{
    private static AnalysisResponse Response(string source, AnalysisLanguage language = AnalysisLanguage.CSharp) =>
        new([new SourceAnalysis("[red]file.cs", language.ToString().ToLowerInvariant(), new TreeSitterCodeAnalyzer().Analyze(source, language))]);

    [Fact]
    public void Json_preserves_syntax_and_adds_metrics_evidence_and_findings()
    {
        var response = Response("class C { void M() { if(a) F(); if(b) G(); if(c) H(); if(d) I(); if(e) J(); } }");
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(response, response.ToText(), OutputFormat.Json);
        terminal.Error.ToString().ShouldBeEmpty();
        using var document = JsonDocument.Parse(terminal.Output.ToString()!);
        document.RootElement.GetProperty("schemaVersion").GetInt32().ShouldBe(2);
        var analysis = document.RootElement.GetProperty("results")[0].GetProperty("analysis");
        analysis.GetProperty("syntaxTree").GetString()!.ShouldContain("method_declaration");
        analysis.GetProperty("hasErrors").GetBoolean().ShouldBeFalse();
        analysis.GetProperty("diagnostics").GetArrayLength().ShouldBe(0);
        analysis.TryGetProperty("metricAvailability", out _).ShouldBeFalse();
        analysis.GetProperty("metricAvailabilities").EnumerateArray()
            .Single(a => a.GetProperty("metric").GetString() == "cyclomaticComplexity")
            .GetProperty("status").GetString().ShouldBe("supported");
        var function = analysis.GetProperty("functions")[0];
        function.TryGetProperty("metricAvailabilities", out _).ShouldBeFalse();
        function.GetProperty("name").GetString().ShouldBe("C.M");
        function.GetProperty("metrics").GetProperty("cyclomaticComplexity").GetInt32().ShouldBe(6);
        function.GetProperty("decisions").GetArrayLength().ShouldBe(5);
        var finding = function.GetProperty("findings")[0];
        finding.GetProperty("ruleCode").GetString().ShouldBe("complexity.cyclomatic");
        finding.GetProperty("severity").GetString().ShouldBe("warning");
        finding.GetProperty("value").GetInt32().ShouldBe(6);
        finding.GetProperty("target").GetInt32().ShouldBe(5);
        finding.GetProperty("suggestions")[0].GetProperty("code").GetString().ShouldBe("refactoring.review-responsibilities");
        finding.GetProperty("suggestions")[0].TryGetProperty("location", out _).ShouldBeFalse();
    }

    [Fact]
    public void Text_includes_guidance_locations_and_escaped_external_text()
    {
        var response = Response("class C { void M() { if(a) F(); if(b) G(); if(c) H(); if(d) I(); if(e) J(); } }");
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(response, response.ToText(), OutputFormat.Text);
        var text = terminal.Output.ToString()!;
        text.ShouldContain("[red]file.cs");
        text.ShouldContain("method_declaration");
        text.ShouldContain("C.M (method) at 0:10");
        text.ShouldContain("cyclomatic complexity 6");
        System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").ShouldContain("target is 5 or below");
        text.ShouldContain("refactoring.review-responsibilities");
        text.ShouldNotContain("\u001b");
        terminal.Error.ToString().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("print('hello')", AnalysisLanguage.Python, "unsupported")]
    [InlineData("class C { int M() { return a ? ; } }", AnalysisLanguage.CSharp, "incomplete")]
    [InlineData("class C {}", AnalysisLanguage.CSharp, "supported")]
    public void Availability_is_explicit_in_both_formats(string source, AnalysisLanguage language, string status)
    {
        var response = Response(source, language);
        response.ToText().ShouldContain($"Cyclomatic complexity: {status}");
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(response, response.ToText(), OutputFormat.Json);
        using var document = JsonDocument.Parse(terminal.Output.ToString()!);
        var analysis = document.RootElement.GetProperty("results")[0].GetProperty("analysis");
        analysis.TryGetProperty("metricAvailability", out _).ShouldBeFalse();
        analysis.GetProperty("metricAvailabilities").EnumerateArray()
            .Single(a => a.GetProperty("metric").GetString() == "cyclomaticComplexity")
            .GetProperty("status").GetString().ShouldBe(status);
        if (status == "incomplete")
        {
            var function = analysis.GetProperty("functions")[0];
            function.GetProperty("status").GetString().ShouldBe("incomplete");
            function.GetProperty("metrics").EnumerateObject().ShouldBeEmpty();
            function.GetProperty("explanation").GetString().ShouldNotBeNullOrEmpty();
        }
    }

    [Fact]
    public void Existing_manually_constructed_results_remain_usable()
    {
        var analysis = new AnalysisResult("(tree)", false, []);
        var response = new AnalysisResponse([new SourceAnalysis("test", "csharp", analysis)]);
        response.ToText().ShouldContain("measurement was not supplied");
        analysis.Functions.ShouldBeEmpty();
    }
}
