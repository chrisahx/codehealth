namespace CodeHealth.Cli.Infrastructure.Terminal;

public interface ITerminal
{
    TextReader Input { get; }
    TextWriter Output { get; }
    TextWriter Error { get; }
    bool IsInputRedirected { get; }
    bool IsOutputRedirected { get; }
    bool IsErrorRedirected { get; }
    bool NoColor { get; }
}
