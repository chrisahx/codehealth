using ErrorOr;

namespace CodeHealth.Cli.Errors;

public static class CliErrors
{
    public static Error MissingInput => Validation("input.required", "No input was provided.", "Pass file arguments, use --files-from <path>, or pipe text into the command.");
    public static Error ConflictingInput => Validation("input.conflict", "File arguments and --files-from cannot be combined.", "Choose one explicit input mode.");
    public static Error EmptyInput => Validation("input.empty", "The input is empty.", "Provide non-empty text or at least one file path.");
    public static Error Cancelled => Error.Failure("execution.cancelled", "The operation was cancelled.");
    public static Error Unexpected => Error.Unexpected("execution.unexpected", "An unexpected internal error occurred.", Metadata("Report this failure with the command and application version; do not include sensitive source code."));

    public static Error Arguments(string message) => Validation("arguments.invalid", message, "Run codehealth analyze --help for usage.");
    public static Error FileNotFound(string path) => Error.NotFound("input.file_not_found", "The input file does not exist.", Metadata("Check the path and try again.", path));
    public static Error ReadFailure(string path) => Error.Failure("input.read_failed", "The input could not be read.", Metadata("Check permissions and ensure the path refers to a readable file.", path));

    public static Error ReferenceReadFailure(string path) => Error.Failure("input.read_failed", "The comparison scope could not be read.", Metadata("Check permissions and ensure the reference path is a readable file or directory.", path));

    private static Error Validation(string code, string message, string hint) => Error.Validation(code, message, Metadata(hint));
    private static Dictionary<string, object> Metadata(string hint, string? target = null)
    {
        var metadata = new Dictionary<string, object> { ["hint"] = hint };
        if (target is not null)
            metadata["target"] = target;
        return metadata;
    }
}
