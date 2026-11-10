using CodeHealth.Cli.Errors;
using ErrorOr;

namespace CodeHealth.Cli.Infrastructure;

public static class CliArguments
{
    public static ErrorOr<string[]> Normalize(IReadOnlyList<string> args)
    {
        var normalized = new List<string>();
        for (var index = 0; index < args.Count; index++)
        {
            var argument = args[index];
            if (argument == "--")
            {
                normalized.AddRange(args.Skip(index));
                break;
            }
            if (argument is "--files-from" or "--format" or "--language" or "--compare-against")
            {
                if (index + 1 >= args.Count || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                    return CliErrors.Arguments($"Option '{argument}' requires a value.");
                // Spectre's strict lexer treats a standalone '-' as an unnamed option.
                // Attaching known option values preserves the Unix stdin convention.
                normalized.Add($"{argument}={args[++index]}");
            }
            else
                normalized.Add(argument);
        }
        return normalized.ToArray();
    }
}
