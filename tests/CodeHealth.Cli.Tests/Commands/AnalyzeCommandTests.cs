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
    [Fact]
    public async Task Invalid_format_does_not_read_input()
    {
        var input = Substitute.For<IInputResolver>();
        var output = Substitute.For<IResultWriter>();
        output.WriteErrors(Arg.Any<IReadOnlyList<Error>>(), OutputFormat.Text).Returns(2);
        var command = new AnalyzeCommand(input, output);
        (await command.ExecuteAsync(null!, new AnalyzeSettings { FormatName = "42" }, CancellationToken.None)).ShouldBe(2);
        await input.DidNotReceiveWithAnyArgs().ResolveAsync(default!, default);
    }

    [Fact]
    public async Task Valid_input_returns_not_implemented_without_fabricating_results()
    {
        var input = Substitute.For<IInputResolver>();
        var output = Substitute.For<IResultWriter>();
        input.ResolveAsync(Arg.Any<InputRequest>(), Arg.Any<CancellationToken>())
            .Returns(ErrorOrFactory.From<IReadOnlyList<InputSource>>([new StandardInputSource("class Example {}")]));
        output.WriteErrors(Arg.Any<IReadOnlyList<Error>>(), OutputFormat.Json).Returns(1);
        var command = new AnalyzeCommand(input, output);
        (await command.ExecuteAsync(null!, new AnalyzeSettings { FormatName = "json" }, CancellationToken.None)).ShouldBe(1);
        output.Received().WriteErrors(Arg.Is<IReadOnlyList<Error>>(e => e[0].Code == "analysis.not_implemented"), OutputFormat.Json);
    }

    [Fact]
    public async Task Expected_input_errors_are_rendered_with_selected_format()
    {
        var input = Substitute.For<IInputResolver>();
        var output = Substitute.For<IResultWriter>();
        input.ResolveAsync(Arg.Any<InputRequest>(), Arg.Any<CancellationToken>()).Returns(CliErrors.EmptyInput);
        output.WriteErrors(Arg.Any<IReadOnlyList<Error>>(), OutputFormat.Json).Returns(2);
        var command = new AnalyzeCommand(input, output);
        using var cancellation = new CancellationTokenSource();
        var settings = new AnalyzeSettings { FormatName = "json", Files = ["one.cs"] };
        (await command.ExecuteAsync(null!, settings, cancellation.Token)).ShouldBe(2);
        await input.Received().ResolveAsync(Arg.Is<InputRequest>(r => r.Files.Single() == "one.cs"), cancellation.Token);
        output.Received().WriteErrors(Arg.Is<IReadOnlyList<Error>>(e => e[0].Code == "input.empty"), OutputFormat.Json);
    }
}
