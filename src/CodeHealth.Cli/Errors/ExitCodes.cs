using ErrorOr;

namespace CodeHealth.Cli.Errors;

public static class ExitCodes
{
    public const int Success = 0;
    public const int Failure = 1;
    public const int InvalidInput = 2;
    public const int InputAccessFailure = 3;
    public const int Cancelled = 130;

    public static int FromErrors(IReadOnlyList<Error> errors)
    {
        if (errors.Any(e => e.Code == "execution.cancelled"))
            return Cancelled;
        if (errors.Any(e => e.Code is "input.file_not_found" or "input.read_failed"))
            return InputAccessFailure;
        return errors.All(e => e.Type == ErrorType.Validation) ? InvalidInput : Failure;
    }
}
