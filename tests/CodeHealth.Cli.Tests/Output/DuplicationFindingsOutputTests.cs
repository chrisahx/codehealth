using System.Text.Json;
using CodeHealth.Analyzer;
using CodeHealth.Analyzer.Metrics.Duplication;
using CodeHealth.Cli.Output;
using Shouldly;

namespace CodeHealth.Cli.Tests.Output;

public sealed class DuplicationFindingsOutputTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Duplication_findings_render_with_group_links_at_function_or_source_scope(bool sourceScope)
    {
        var analysis = new TreeSitterCodeAnalyzer().Analyze("class C { void M() { Write(value); } }", AnalysisLanguage.CSharp);
        var report = new DuplicationAnalyzer(new DuplicationOptions { MinimumTokens = 5, MinimumCodeLines = 1 })
            .Compare([new DuplicationInput("[target]", analysis), new DuplicationInput("ref", analysis, false)]);
        if (sourceScope)
            analysis = new AnalysisResult(analysis.SyntaxTree, false, analysis.Diagnostics, analysis.MetricAvailability, [], analysis.MetricAvailabilities);
        analysis = DuplicationFindings.Apply("[target]", analysis, report);
        var response = new AnalysisResponse([new SourceAnalysis("[target]", "csharp", analysis)], report);
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(response, response.ToText(), OutputFormat.Json);
        using var document = JsonDocument.Parse(terminal.Output.ToString()!);
        var jsonAnalysis = document.RootElement.GetProperty("results")[0].GetProperty("analysis");
        var owner = sourceScope ? jsonAnalysis : jsonAnalysis.GetProperty("functions")[0];
        var finding = owner.GetProperty("findings").EnumerateArray().ShouldHaveSingleItem();
        finding.GetProperty("ruleCode").GetString().ShouldBe("maintainability.duplication");
        finding.GetProperty("groupId").GetString().ShouldBe(report.Groups[0].Id);
        finding.GetProperty("suggestions").GetArrayLength().ShouldBe(1);
        finding.GetProperty("location").GetProperty("start").GetProperty("column").GetInt32().ShouldBe(21);
        terminal.Error.ToString().ShouldBeEmpty();

        var textTerminal = new TestTerminal();
        new ResultWriter(textTerminal).WriteResult(response, response.ToText(), OutputFormat.Text);
        var text = textTerminal.Output.ToString()!;
        text.Split("warning maintainability.duplication").Length.ShouldBe(2);
        text.ShouldContain("[target]");
        text.ShouldContain("Duplicate group duplication-1");
        text.ShouldContain("duplication.review-shared-behavior");
    }
}
