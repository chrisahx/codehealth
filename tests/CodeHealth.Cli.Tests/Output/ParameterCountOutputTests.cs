using System.Text.Json;
using CodeHealth.Analyzer;
using CodeHealth.Cli.Output;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace CodeHealth.Cli.Tests.Output;

public sealed class ParameterCountOutputTests
{
    private static AnalysisResponse Response(string source, AnalysisLanguage language = AnalysisLanguage.CSharp) =>
        new([new SourceAnalysis("[red]source.cs", language.ToString().ToLowerInvariant(), new TreeSitterCodeAnalyzer().Analyze(source, language))]);

    [Theory]
    [InlineData("int a, int b, int c", 3, 0)]
    [InlineData("int a, int b, int c, int d", 4, 1)]
    public void Json_reports_both_metrics_and_the_default_threshold(string parameters, int count, int findings)
    {
        var response = Response($"class C {{ void M({parameters}) {{}} }}");
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(response, response.ToText(), OutputFormat.Json);
        terminal.Error.ToString().ShouldBeEmpty();
        using var document = JsonDocument.Parse(terminal.Output.ToString()!);
        document.RootElement.GetProperty("schemaVersion").GetInt32().ShouldBe(2);
        var analysis = document.RootElement.GetProperty("results")[0].GetProperty("analysis");
        analysis.TryGetProperty("metricAvailability", out _).ShouldBeFalse();
        var availability = analysis.GetProperty("metricAvailabilities").EnumerateArray().Single(a => a.GetProperty("metric").GetString() == "parameterCount");
        availability.GetProperty("policy").GetString().ShouldBe("csharp-parameter-count-v1");
        availability.GetProperty("status").GetString().ShouldBe("supported");
        var function = analysis.GetProperty("functions")[0];
        function.TryGetProperty("metricAvailabilities", out _).ShouldBeFalse();
        function.GetProperty("metrics").GetProperty("parameterCount").GetInt32().ShouldBe(count);
        function.GetProperty("metrics").GetProperty("cyclomaticComplexity").GetInt32().ShouldBe(1);
        function.GetProperty("findings").GetArrayLength().ShouldBe(findings);
        if (findings > 0)
        {
            var finding = function.GetProperty("findings")[0];
            finding.GetProperty("ruleCode").GetString().ShouldBe("design.parameter-count");
            finding.GetProperty("value").GetInt32().ShouldBe(count);
            finding.GetProperty("target").GetInt32().ShouldBe(3);
            finding.GetProperty("suggestions").GetArrayLength().ShouldBeGreaterThan(0);
        }
    }

    [Fact]
    public void Text_displays_measurements_guidance_and_escaped_source()
    {
        var response = Response("class C { void M(int a, int b, int c, int d) {} }");
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(response, response.ToText(), OutputFormat.Text);
        var text = terminal.Output.ToString()!;
        text.ShouldContain("[red]source.cs");
        text.ShouldContain("Parameter count: supported");
        System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").ShouldContain("cyclomatic complexity 1, parameter count 4");
        text.ShouldContain("design.parameter-count");
        text.ShouldContain("refactoring.consider-parameter-object");
        text.ShouldNotContain("\u001b");
        terminal.Error.ToString().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("print('hello')", AnalysisLanguage.Python, "unsupported")]
    [InlineData("class C { int M(int a) => a ? ; }", AnalysisLanguage.CSharp, "incomplete")]
    [InlineData("class C {}", AnalysisLanguage.CSharp, "supported")]
    public void Text_reports_parameter_availability(string source, AnalysisLanguage language, string status) =>
        Response(source, language).ToText().ShouldContain($"Parameter count: {status}");

    [Fact]
    public void Omitted_anonymous_parameter_list_has_an_explanation_in_text() =>
        Response("class C { Action f = delegate {}; }").ToText().ShouldContain("parameter count unsupported: This anonymous method omits its parameter list");

    [Fact]
    public void Di_accepts_the_parameter_target()
    {
        using var provider = new ServiceCollection().AddSingleton(new AnalyzerOptions { ParameterCountTarget = 1 })
            .AddCodeHealthAnalyzer().BuildServiceProvider();
        provider.GetRequiredService<ICodeAnalyzer>().Analyze("void M(int x, int y) {}", AnalysisLanguage.CSharp)
            .Functions.Single().Findings.Single().Target.ShouldBe(1);
    }
}
