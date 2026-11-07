namespace CodeHealth.Cli.Infrastructure.Terminal;

public sealed class SystemTerminal : ITerminal, IDisposable
{
    // Console.In's synchronized reader can block before returning an async task.
    // Use an independent reader so cancellation can stop waiting on an open pipe.
    public TextReader Input { get; } = new StreamReader(Console.OpenStandardInput(), Console.InputEncoding, leaveOpen: true);
    public TextWriter Output => Console.Out;
    public TextWriter Error => Console.Error;
    public bool IsInputRedirected => Console.IsInputRedirected;
    public bool IsOutputRedirected => Console.IsOutputRedirected;
    public bool IsErrorRedirected => Console.IsErrorRedirected;
    public bool NoColor => Environment.GetEnvironmentVariable("NO_COLOR") is not null;
    public void Dispose() => Input.Dispose();
}
