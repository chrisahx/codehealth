using ErrorOr;

namespace CodeHealth.Cli.Errors;

public sealed record ErrorResponse(int SchemaVersion, IReadOnlyList<ErrorDetail> Errors)
{
    public static ErrorResponse From(IReadOnlyList<Error> errors) => new(1,
        errors.Select(e => new ErrorDetail(e.Code, e.Description,
            GetMetadata(e, "target"), GetMetadata(e, "hint"))).ToArray());

    private static string? GetMetadata(Error error, string key) =>
        error.Metadata?.TryGetValue(key, out var value) == true ? value as string : null;
}

public sealed record ErrorDetail(string Code, string Message, string? Target, string? Hint);
