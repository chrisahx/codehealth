using CodeHealth.Cli.Errors;
using ErrorOr;
using Shouldly;

namespace CodeHealth.Cli.Tests.Errors;

public sealed class ExitCodesTests
{
    [Theory]
    [MemberData(nameof(Cases))]
    public void Errors_map_to_documented_exit_codes(Error error, int expected) =>
        ExitCodes.FromErrors([error]).ShouldBe(expected);

    public static IEnumerable<object[]> Cases()
    {
        yield return [CliErrors.MissingInput, 2];
        yield return [CliErrors.ConflictingInput, 2];
        yield return [CliErrors.EmptyInput, 2];
        yield return [CliErrors.FileNotFound("file"), 3];
        yield return [CliErrors.ReadFailure("file"), 3];
        yield return [CliErrors.NotImplemented, 1];
        yield return [CliErrors.Unexpected, 1];
        yield return [CliErrors.Cancelled, 130];
    }
}
