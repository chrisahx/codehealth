using CodeHealth.Cli.Output;

namespace CodeHealth.Cli.Infrastructure;

// A best-effort bootstrap scan lets parser failures honor --format json too.
// Spectre remains the authority for validating the actual arguments.
public static class OutputFormatDetection
{
    public static OutputFormat Detect(IReadOnlyList<string> args)
    {
        var format = OutputFormat.Text;
        for (var index = 0; index < args.Count; index++)
        {
            var argument = args[index];
            if (argument == "--")
                break;
            if (argument is "--files-from" or "--language" or "--compare-against" && index + 1 < args.Count
                && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                index++;
                continue;
            }
            string? value = null;
            if (argument == "--format" && index + 1 < args.Count)
                value = args[++index];
            else if (argument.StartsWith("--format=", StringComparison.Ordinal))
                value = argument[9..];
            if (string.Equals(value, "json", StringComparison.OrdinalIgnoreCase))
                format = OutputFormat.Json;
            else if (string.Equals(value, "text", StringComparison.OrdinalIgnoreCase))
                format = OutputFormat.Text;
        }
        return format;
    }
}
