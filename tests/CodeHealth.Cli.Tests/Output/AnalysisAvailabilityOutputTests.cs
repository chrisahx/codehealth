using System.Text.Json;
using CodeHealth.Analyzer;
using CodeHealth.Cli.Output;
using Shouldly;

namespace CodeHealth.Cli.Tests.Output;

public sealed class AnalysisAvailabilityOutputTests
{
    [Theory]
    [InlineData("class C {}", AnalysisLanguage.CSharp, "supported")]
    [InlineData("void M() {} void N() {}", AnalysisLanguage.CSharp, "supported")]
    [InlineData("class C { Action f = delegate {}; }", AnalysisLanguage.CSharp, "supported")]
    [InlineData("class C { int Bad() => a ? ; int Good() => 1; }", AnalysisLanguage.CSharp, "incomplete")]
    [InlineData("def f(): pass", AnalysisLanguage.Python, "unsupported")]
    public void Json_contains_one_availability_list_per_source_without_mutating_library_results(
        string source, AnalysisLanguage language, string status)
    {
        var result = new TreeSitterCodeAnalyzer().Analyze(source, language);
        var response = new AnalysisResponse([new SourceAnalysis("stdin", language.ToString().ToLowerInvariant(), result)]);
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(response, response.ToText(), OutputFormat.Json);
        terminal.Error.ToString().ShouldBeEmpty();
        using var document = JsonDocument.Parse(terminal.Output.ToString()!);
        document.RootElement.GetProperty("schemaVersion").GetInt32().ShouldBe(2);
        var analysis = document.RootElement.GetProperty("results")[0].GetProperty("analysis");
        analysis.TryGetProperty("metricAvailability", out _).ShouldBeFalse();
        var availabilities = analysis.GetProperty("metricAvailabilities").EnumerateArray().ToArray();
        availabilities.Select(a => a.GetProperty("metric").GetString()).ShouldBe([
            "cyclomaticComplexity", "parameterCount", "functionLineCount", "duplication"]);
        availabilities.ShouldAllBe(a => a.GetProperty("status").GetString() == status);
        foreach (var function in analysis.GetProperty("functions").EnumerateArray())
        {
            function.TryGetProperty("metricAvailability", out _).ShouldBeFalse();
            function.TryGetProperty("metricAvailabilities", out _).ShouldBeFalse();
            function.TryGetProperty("metrics", out _).ShouldBeTrue();
            function.TryGetProperty("findings", out _).ShouldBeTrue();
        }
        result.MetricAvailability.Status.ShouldBe(status);
        result.MetricAvailabilities.Count.ShouldBe(4);
        result.Functions.ShouldAllBe(f => f.MetricAvailabilities != null && f.MetricAvailabilities.Count == 3);
    }

    [Fact]
    public void Omitted_parameter_list_still_omits_the_measurement_and_explains_it_in_text()
    {
        var result = new TreeSitterCodeAnalyzer().Analyze("class C { Action f = delegate {}; }", AnalysisLanguage.CSharp);
        var response = new AnalysisResponse([new SourceAnalysis("stdin", "csharp", result)]);
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(response, response.ToText(), OutputFormat.Json);
        using var document = JsonDocument.Parse(terminal.Output.ToString()!);
        var function = document.RootElement.GetProperty("results")[0].GetProperty("analysis").GetProperty("functions")[0];
        function.GetProperty("metrics").TryGetProperty("parameterCount", out _).ShouldBeFalse();
        response.ToText().ShouldContain("parameter count unsupported: This anonymous method omits its parameter list");
    }
}
