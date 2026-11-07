using CodeHealth.Cli.Infrastructure;
using CodeHealth.Cli.Infrastructure.Terminal;

using var terminal = new SystemTerminal();
using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += cancelHandler;
try
{
    return await CliApplication.RunAsync(args, terminal, cancellation.Token);
}
finally
{
    Console.CancelKeyPress -= cancelHandler;
}
