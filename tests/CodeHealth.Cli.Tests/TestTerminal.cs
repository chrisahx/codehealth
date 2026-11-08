using CodeHealth.Cli.Infrastructure.Terminal;

namespace CodeHealth.Cli.Tests;

internal sealed class TestTerminal(string input = "", bool redirected = true) : ITerminal
{
    public TextReader Input { get; } = new StringReader(input);
    public TextWriter Output { get; } = new StringWriter();
    public TextWriter Error { get; } = new StringWriter();
    public bool IsInputRedirected { get; } = redirected;
    public bool IsOutputRedirected => true;
    public bool IsErrorRedirected => true;
    public bool NoColor => true;
}
