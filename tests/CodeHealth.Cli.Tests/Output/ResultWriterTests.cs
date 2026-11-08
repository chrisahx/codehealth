using System.Text.Json;
using CodeHealth.Cli.Errors;
using CodeHealth.Cli.Infrastructure.Terminal;
using CodeHealth.Cli.Output;
using Shouldly;
using Spectre.Console;
using Spectre.Console.Testing;

namespace CodeHealth.Cli.Tests.Output;

public sealed class ResultWriterTests
{
    [Fact]
    public void Json_errors_are_stable_and_only_written_to_stderr()
    {
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteErrors([CliErrors.FileNotFound("[red]file.cs")], OutputFormat.Json).ShouldBe(3);
        terminal.Output.ToString().ShouldBeEmpty();
        using var document = JsonDocument.Parse(terminal.Error.ToString()!);
        document.RootElement.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        var error = document.RootElement.GetProperty("errors")[0];
        error.GetProperty("code").GetString().ShouldBe("input.file_not_found");
        error.GetProperty("target").GetString().ShouldBe("[red]file.cs");
        terminal.Error.ToString()!.ShouldNotContain("\u001b");
    }

    [Fact]
    public void Human_errors_escape_markup_and_include_hints()
    {
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteErrors([CliErrors.FileNotFound("[red]file.cs")], OutputFormat.Text);
        terminal.Error.ToString()!.ShouldContain("[red]file.cs");
        terminal.Error.ToString()!.ShouldContain("Hint:");
        terminal.Error.ToString()!.ShouldNotContain("\u001b");
        terminal.Output.ToString().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(OutputFormat.Text)]
    [InlineData(OutputFormat.Json)]
    public void Results_only_go_to_stdout(OutputFormat format)
    {
        var terminal = new TestTerminal();
        new ResultWriter(terminal).WriteResult(new { Count = 2 }, "[bold]two", format);
        terminal.Error.ToString().ShouldBeEmpty();
        if (format == OutputFormat.Json)
        {
            using var document = JsonDocument.Parse(terminal.Output.ToString()!);
            document.RootElement.GetProperty("count").GetInt32().ShouldBe(2);
        }
        else
            terminal.Output.ToString()!.ShouldContain("[bold]two");
    }

    [Fact]
    public void No_color_disables_ansi_even_for_a_terminal()
    {
        using var writer = new StringWriter();
        TerminalConsole.Create(writer, redirected: false, noColor: true).MarkupLine("[red]error[/]");
        writer.ToString().ShouldNotContain("\u001b");
    }

    [Fact]
    public void Spectre_can_capture_rendered_text_without_global_console_state()
    {
        var console = new TestConsole();
        console.MarkupLine(Markup.Escape("[red]external text"));
        console.Output.ShouldContain("[red]external text");
    }
}
