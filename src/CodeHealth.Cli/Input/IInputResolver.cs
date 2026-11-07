using ErrorOr;

namespace CodeHealth.Cli.Input;

public interface IInputResolver
{
    Task<ErrorOr<IReadOnlyList<InputSource>>> ResolveAsync(InputRequest request, CancellationToken cancellationToken);
}
