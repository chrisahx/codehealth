using CodeHealth.Cli.Infrastructure;
using Shouldly;

namespace CodeHealth.Cli.Tests.Infrastructure;

public sealed class CliArgumentsTests
{
    [Fact]
    public void Unix_stdin_marker_is_attached_to_its_option()
    {
        CliArguments.Normalize(["analyze", "--files-from", "-", "--language", "python", "--format", "json"]).Value
            .ShouldBe(["analyze", "--files-from=-", "--language=python", "--format=json"]);
    }

    [Theory]
    [InlineData("--files-from")]
    [InlineData("--format")]
    [InlineData("--language")]
    [InlineData("--compare-against")]
    public void Missing_option_values_return_usage_errors(string option)
    {
        CliArguments.Normalize(["analyze", option]).FirstError.Code.ShouldBe("arguments.invalid");
        CliArguments.Normalize(["analyze", option, "--help"]).FirstError.Code.ShouldBe("arguments.invalid");
    }

    [Fact]
    public void Arguments_after_separator_are_not_modified() =>
        CliArguments.Normalize(["analyze", "--", "--format", "json"]).Value
            .ShouldBe(["analyze", "--", "--format", "json"]);

    [Fact]
    public void Reference_path_values_are_attached() =>
        CliArguments.Normalize(["analyze", "--compare-against", "ref.cs", "--format", "json"]).Value
            .ShouldBe(["analyze", "--compare-against=ref.cs", "--format=json"]);

    [Fact]
    public void Already_attached_values_are_preserved() =>
        CliArguments.Normalize(["analyze", "--files-from=--manifest"]).Value
            .ShouldBe(["analyze", "--files-from=--manifest"]);
}
