using System.Text.Json;
using CodeHealth.Analyzer;
using CodeHealth.Cli.Output;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace CodeHealth.Cli.Tests.Output;

public sealed class FunctionLineCountOutputTests
{
    private static AnalysisResponse Response(string source, AnalysisLanguage language = AnalysisLanguage.CSharp) =>
        new([new SourceAnalysis("[red]source.cs", language.ToString().ToLowerInvariant(), new TreeSitterCodeAnalyzer().Analyze(source, language))]);

    [Theory]
    [InlineData(30)]
    [InlineData(31)]
    public void Json_adds_line_count_and_preserves_existing_metrics(int count)
    {
        var response = Response("void M() {\n" + string.Join("\n", Enumerable.Repeat("F();", count)) + "\n}");
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(response, response.ToText(), OutputFormat.Json);
        terminal.Error.ToString().ShouldBeEmpty();
        using var document = JsonDocument.Parse(terminal.Output.ToString()!);
        document.RootElement.GetProperty("schemaVersion").GetInt32().ShouldBe(2);
        var analysis = document.RootElement.GetProperty("results")[0].GetProperty("analysis");
        analysis.TryGetProperty("metricAvailability", out _).ShouldBeFalse();
        var availability = analysis.GetProperty("metricAvailabilities").EnumerateArray()
            .Single(a => a.GetProperty("metric").GetString() == "functionLineCount");
        availability.GetProperty("policy").GetString().ShouldBe("csharp-function-line-count-v1");
        availability.GetProperty("status").GetString().ShouldBe("supported");
        var function = analysis.GetProperty("functions")[0];
        function.GetProperty("metrics").GetProperty("functionLineCount").GetInt32().ShouldBe(count);
        function.GetProperty("metrics").GetProperty("cyclomaticComplexity").GetInt32().ShouldBe(1);
        function.GetProperty("metrics").GetProperty("parameterCount").GetInt32().ShouldBe(0);
        function.TryGetProperty("metricAvailabilities", out _).ShouldBeFalse();
        function.GetProperty("findings").GetArrayLength().ShouldBe(count > 30 ? 1 : 0);
        if (count > 30)
        {
            var finding = function.GetProperty("findings")[0];
            finding.GetProperty("ruleCode").GetString().ShouldBe("maintainability.function-line-count");
            finding.GetProperty("value").GetInt32().ShouldBe(count);
            finding.GetProperty("target").GetInt32().ShouldBe(30);
        }
    }

    [Fact]
    public void Text_displays_measurement_guidance_and_escaped_source()
    {
        var response = Response("void M() {\n" + string.Join("\n", Enumerable.Repeat("F();", 31)) + "\n}");
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(response, response.ToText(), OutputFormat.Text);
        var text = terminal.Output.ToString()!;
        text.ShouldContain("[red]source.cs");
        text.ShouldContain("Function body line count: supported");
        System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").ShouldContain("function body line count 31");
        text.ShouldContain("maintainability.function-line-count");
        text.ShouldContain("refactoring.review-function-responsibilities");
        text.ShouldNotContain("\u001b");
        terminal.Error.ToString().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("print('hello')", AnalysisLanguage.Python, "unsupported")]
    [InlineData("class C { int M() => a ? ; }", AnalysisLanguage.CSharp, "incomplete")]
    [InlineData("class C {}", AnalysisLanguage.CSharp, "supported")]
    public void Text_reports_line_count_availability(string source, AnalysisLanguage language, string status) =>
        Response(source, language).ToText().ShouldContain($"Function body line count: {status}");

    [Fact]
    public void Di_accepts_the_line_count_target()
    {
        using var provider = new ServiceCollection().AddSingleton(new AnalyzerOptions { FunctionLineCountTarget = 0 })
            .AddCodeHealthAnalyzer().BuildServiceProvider();
        provider.GetRequiredService<ICodeAnalyzer>().Analyze("void M() { F(); }", AnalysisLanguage.CSharp)
            .Functions.Single().Findings.Single().Target.ShouldBe(0);
    }
}
