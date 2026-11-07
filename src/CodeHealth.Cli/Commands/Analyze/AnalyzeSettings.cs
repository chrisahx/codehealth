using System.ComponentModel;
using Spectre.Console.Cli;

namespace CodeHealth.Cli.Commands.Analyze;

public sealed class AnalyzeSettings : CliSettings
{
    [CommandArgument(0, "[FILES]")]
    [Description("Files to analyze. Without explicit inputs, redirected stdin is read as text.")]
    public string[] Files { get; set; } = [];

    [CommandOption("--files-from <PATH>")]
    [Description("Read newline-delimited file paths from PATH, or from stdin with '-'.")]
    public string? FilesFrom { get; set; }
}
