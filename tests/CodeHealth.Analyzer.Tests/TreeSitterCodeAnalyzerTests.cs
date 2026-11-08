using CodeHealth.Analyzer;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;

namespace CodeHealth.Analyzer.Tests;

public sealed class TreeSitterCodeAnalyzerTests
{
    [Theory]
    [InlineData(AnalysisLanguage.Python, "print('hello')", "module")]
    [InlineData(AnalysisLanguage.JavaScript, "console.log('hello');", "program")]
    [InlineData(AnalysisLanguage.CSharp, "class Example {}", "compilation_unit")]
    [InlineData(AnalysisLanguage.Json, "{\"hello\":42}", "document")]
    public void Parses_selected_grammar(AnalysisLanguage language, string content, string root)
    {
        var result = new TreeSitterCodeAnalyzer().Analyze(content, language);
        result.HasErrors.ShouldBeFalse();
        result.Diagnostics.ShouldBeEmpty();
        result.SyntaxTree.ShouldStartWith($"({root}");
    }

    public static TheoryData<AnalysisLanguage> Languages => new(Enum.GetValues<AnalysisLanguage>());

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_advertised_grammar_can_be_loaded(AnalysisLanguage language) =>
        new TreeSitterCodeAnalyzer().Analyze("", language).SyntaxTree.ShouldNotBeEmpty();

    [Theory]
    [InlineData("{\"a\":1", true)]
    [InlineData("???", false)]
    public void Reports_missing_and_error_nodes(string content, bool missing)
    {
        var result = new TreeSitterCodeAnalyzer().Analyze(content, AnalysisLanguage.Json);
        result.HasErrors.ShouldBeTrue();
        result.Diagnostics.ShouldContain(d => d.IsMissing == missing);
    }

    [Fact]
    public void Positions_are_zero_based_utf16_and_results_survive_subsequent_calls()
    {
        var analyzer = new TreeSitterCodeAnalyzer();
        var result = analyzer.Analyze("[\"😀\",\n???]", AnalysisLanguage.Json);
        var diagnostic = result.Diagnostics.Last(d => d.NodeType == "ERROR");
        diagnostic.Start.Row.ShouldBe(1);
        diagnostic.Start.Column.ShouldBe(0);
        var sameLine = analyzer.Analyze("[\"😀\",???]", AnalysisLanguage.Json);
        sameLine.Diagnostics.Last(d => d.NodeType == "ERROR").Start.Column.ShouldBe(6);
        result.SyntaxTree.ShouldContain("ERROR");
    }

    [Fact]
    public void Cancellation_and_invalid_arguments_are_preserved()
    {
        var analyzer = new TreeSitterCodeAnalyzer();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Should.Throw<OperationCanceledException>(() => analyzer.Analyze("x", AnalysisLanguage.Python, cancellation.Token));
        Should.Throw<ArgumentNullException>(() => analyzer.Analyze(null!, AnalysisLanguage.Python));
        Should.Throw<ArgumentOutOfRangeException>(() => analyzer.Analyze("", (AnalysisLanguage)999));
    }

    [Fact]
    public void Registration_is_idempotent_and_preserves_overrides()
    {
        var services = new ServiceCollection();
        services.AddCodeHealthAnalyzer().ShouldBeSameAs(services);
        services.AddCodeHealthAnalyzer();
        services.Count(d => d.ServiceType == typeof(ICodeAnalyzer)).ShouldBe(1);
        var custom = Substitute.For<ICodeAnalyzer>();
        var overrides = new ServiceCollection();
        overrides.AddSingleton(custom);
        overrides.AddCodeHealthAnalyzer();
        overrides.Single(d => d.ServiceType == typeof(ICodeAnalyzer)).ImplementationInstance.ShouldBeSameAs(custom);
    }
}
