using System.ComponentModel;
using CodeHealth.Cli.Output;
using Spectre.Console.Cli;

namespace CodeHealth.Cli.Commands;

public abstract class CliSettings : CommandSettings
{
    [CommandOption("--format <FORMAT>")]
    [Description("Output format: text or json. Errors use the same format on stderr.")]
    [DefaultValue("text")]
    public string FormatName { get; set; } = "text";

    public OutputFormat Format => string.Equals(FormatName, "json", StringComparison.OrdinalIgnoreCase)
        ? OutputFormat.Json : OutputFormat.Text;

    public bool HasValidFormat => string.Equals(FormatName, "text", StringComparison.OrdinalIgnoreCase)
        || string.Equals(FormatName, "json", StringComparison.OrdinalIgnoreCase);
}
