using System.Text.Json;
using CodeHealth.Cli.Infrastructure;
using CodeHealth.Cli.Output;
using NSubstitute;
using Shouldly;

namespace CodeHealth.Cli.Tests.Infrastructure;

public sealed class CliApplicationTests
{
    [Theory]
    [InlineData("--format", "json")]
    [InlineData("--format=JSON")]
    public void Bootstrap_detection_supports_both_option_forms(params string[] args) =>
        OutputFormatDetection.Detect(args).ShouldBe(OutputFormat.Json);

    [Fact]
    public void Bootstrap_detection_ignores_literals_and_manifest_values()
    {
        OutputFormatDetection.Detect(["--", "--format", "json"]).ShouldBe(OutputFormat.Text);
        OutputFormatDetection.Detect(["--files-from=--format=json"]).ShouldBe(OutputFormat.Text);
        OutputFormatDetection.Detect(["--language=--format=json"]).ShouldBe(OutputFormat.Text);
        OutputFormatDetection.Detect(["--compare-against=--format=json"]).ShouldBe(OutputFormat.Text);
        OutputFormatDetection.Detect(["--compare-against", "json", "--format", "text"]).ShouldBe(OutputFormat.Text);
        OutputFormatDetection.Detect(["--compare-against", "refs", "--format", "json"]).ShouldBe(OutputFormat.Json);
        OutputFormatDetection.Detect(["--language", "json", "--format", "text"]).ShouldBe(OutputFormat.Text);
        OutputFormatDetection.Detect(["--language", "python", "--format", "json"]).ShouldBe(OutputFormat.Json);
    }

    [Fact]
    public async Task Missing_terminal_input_is_a_usage_error()
    {
        var terminal = new TestTerminal(redirected: false);
        (await CliApplication.RunAsync(["analyze", "--language", "csharp", "--format", "json"], terminal)).ShouldBe(2);
        terminal.Error.ToString()!.ShouldContain("input.required");
    }

    [Fact]
    public async Task Cancelled_application_returns_130()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var terminal = new TestTerminal("source");
        (await CliApplication.RunAsync(["analyze", "--language", "csharp", "--format", "json"], terminal, cancellation.Token)).ShouldBe(130);
        terminal.Error.ToString()!.ShouldContain("execution.cancelled");
    }

    [Fact]
    public async Task Unexpected_errors_do_not_expose_exception_details()
    {
        var terminal = NSubstitute.Substitute.For<CodeHealth.Cli.Infrastructure.Terminal.ITerminal>();
        using var error = new StringWriter();
        using var output = new StringWriter();
        terminal.Error.Returns(error);
        terminal.Output.Returns(output);
        terminal.IsInputRedirected.Returns(true);
        terminal.IsOutputRedirected.Returns(true);
        terminal.IsErrorRedirected.Returns(true);
        terminal.Input.Returns(_ => throw new InvalidOperationException("secret stack details"));
        (await CliApplication.RunAsync(["analyze", "--language", "csharp", "--format", "json"], terminal)).ShouldBe(1);
        using var document = JsonDocument.Parse(error.ToString());
        document.RootElement.GetProperty("errors")[0].GetProperty("code").GetString().ShouldBe("execution.unexpected");
        error.ToString().ShouldNotContain("secret");
    }
}
