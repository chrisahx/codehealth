using Spectre.Console;

namespace CodeHealth.Cli.Infrastructure.Terminal;

public static class TerminalConsole
{
    public static IAnsiConsole Create(TextWriter writer, bool redirected, bool noColor) =>
        AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = redirected || noColor ? AnsiSupport.No : AnsiSupport.Detect,
            ColorSystem = noColor ? ColorSystemSupport.NoColors : ColorSystemSupport.Detect,
            Interactive = InteractionSupport.No,
        });
}
