using ErrorOr;

namespace CodeHealth.Cli.Output;

public interface IResultWriter
{
    void WriteResult<T>(T result, string text, OutputFormat format);
    int WriteErrors(IReadOnlyList<Error> errors, OutputFormat format);
}
