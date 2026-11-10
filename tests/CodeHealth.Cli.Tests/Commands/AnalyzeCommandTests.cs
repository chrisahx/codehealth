using CodeHealth.Analyzer;
using CodeHealth.Cli.Commands.Analyze;
using CodeHealth.Cli.Errors;
using CodeHealth.Cli.Input;
using CodeHealth.Cli.Output;
using ErrorOr;
using NSubstitute;
using Shouldly;

namespace CodeHealth.Cli.Tests.Commands;

public sealed class AnalyzeCommandTests
{
    private readonly IInputResolver input = Substitute.For<IInputResolver>();
    private readonly IResultWriter output = Substitute.For<IResultWriter>();
    private readonly IInputFileSystem files = Substitute.For<IInputFileSystem>();
    private readonly ICodeAnalyzer analyzer = Substitute.For<ICodeAnalyzer>();

    private readonly IReferenceResolver references = Substitute.For<IReferenceResolver>();

    private AnalyzeCommand Command => new(input, output, files, analyzer, references, new());

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    [InlineData("42")]
    [InlineData("C,Cpp")]
    public async Task Invalid_language_does_not_read_input(string? language)
    {
        output.WriteErrors(Arg.Any<IReadOnlyList<Error>>(), OutputFormat.Text).Returns(2);
        (await Command.ExecuteAsync(null!, new AnalyzeSettings { Language = language }, default)).ShouldBe(2);
        await input.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default);
    }

    [Fact]
    public async Task Invalid_format_does_not_read_input()
    {
        output.WriteErrors(Arg.Any<IReadOnlyList<Error>>(), OutputFormat.Text).Returns(2);
        (await Command.ExecuteAsync(null!, new AnalyzeSettings { FormatName = "42" }, default)).ShouldBe(2);
        await input.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Source_content_and_language_are_passed_to_analyzer(bool fromFile)
    {
        const string content = "print('hello')";
        InputSource source = fromFile ? new FileInputSource("example.py") : new StandardInputSource(content);
        input.ResolveAsync(Arg.Any<InputRequest>(), Arg.Any<CancellationToken>())
            .Returns(ErrorOrFactory.From<IReadOnlyList<InputSource>>([source]));
        files.OpenText("example.py").Returns(_ => new StringReader(content));
        var result = new AnalysisResult("(module)", false, []);
        using var cancellation = new CancellationTokenSource();
        analyzer.Analyze(content, AnalysisLanguage.Python, cancellation.Token).Returns(result);
        var settings = new AnalyzeSettings { Language = "PYTHON", FormatName = "json" };
        (await Command.ExecuteAsync(null!, settings, cancellation.Token)).ShouldBe(0);
        analyzer.Received(1).Analyze(content, AnalysisLanguage.Python, cancellation.Token);
        output.Received().WriteResult(Arg.Is<AnalysisResponse>(r => r.Results.Single().Analysis == result), Arg.Any<string>(), OutputFormat.Json);
    }

    [Fact]
    public async Task Expected_input_errors_are_rendered_with_selected_format()
    {
        input.ResolveAsync(Arg.Any<InputRequest>(), Arg.Any<CancellationToken>()).Returns(CliErrors.EmptyInput);
        output.WriteErrors(Arg.Any<IReadOnlyList<Error>>(), OutputFormat.Json).Returns(2);
        var settings = new AnalyzeSettings { Language = "csharp", FormatName = "json", Files = ["one.cs"] };
        (await Command.ExecuteAsync(null!, settings, default)).ShouldBe(2);
        output.Received().WriteErrors(Arg.Is<IReadOnlyList<Error>>(e => e[0].Code == "input.empty"), OutputFormat.Json);
    }

    [Fact]
    public async Task Unsupported_reference_language_is_rejected_before_io()
    {
        output.WriteErrors(Arg.Any<IReadOnlyList<Error>>(), OutputFormat.Json).Returns(2);
        var settings = new AnalyzeSettings { Language = "python", CompareAgainst = "refs", FormatName = "json" };
        (await Command.ExecuteAsync(null!, settings, default)).ShouldBe(2);
        await input.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default);
        references.DidNotReceiveWithAnyArgs().Resolve(default!, default);
    }

    [Fact]
    public async Task Reference_read_failure_does_not_emit_partial_results()
    {
        input.ResolveAsync(Arg.Any<InputRequest>(), Arg.Any<CancellationToken>())
            .Returns(ErrorOrFactory.From<IReadOnlyList<InputSource>>([new StandardInputSource("class C {}")]));
        references.Resolve("refs", default).Returns(ErrorOrFactory.From<IReadOnlyList<string>>(["gone.cs"]));
        analyzer.Analyze(Arg.Any<string>(), AnalysisLanguage.CSharp, default).Returns(new AnalysisResult("tree", false, []));
        files.OpenText("gone.cs").Returns(_ => throw new UnauthorizedAccessException());
        output.WriteErrors(Arg.Any<IReadOnlyList<Error>>(), OutputFormat.Json).Returns(3);
        var settings = new AnalyzeSettings { Language = "csharp", CompareAgainst = "refs", FormatName = "json" };
        (await Command.ExecuteAsync(null!, settings, default)).ShouldBe(3);
        output.DidNotReceiveWithAnyArgs().WriteResult(default(AnalysisResponse)!, default!, default);
    }

    [Fact]
    public async Task File_disappearing_after_resolution_is_an_input_error()
    {
        input.ResolveAsync(Arg.Any<InputRequest>(), Arg.Any<CancellationToken>())
            .Returns(ErrorOrFactory.From<IReadOnlyList<InputSource>>([new FileInputSource("gone.py")]));
        files.OpenText("gone.py").Returns(_ => throw new FileNotFoundException());
        output.WriteErrors(Arg.Any<IReadOnlyList<Error>>(), OutputFormat.Text).Returns(3);
        (await Command.ExecuteAsync(null!, new AnalyzeSettings { Language = "python" }, default)).ShouldBe(3);
        analyzer.DidNotReceiveWithAnyArgs().Analyze(default!, default, default);
        output.DidNotReceiveWithAnyArgs().WriteResult(default(AnalysisResponse)!, default!, default);
    }
}
