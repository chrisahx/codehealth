using System.ComponentModel;
using Spectre.Console.Cli;

namespace CodeHealth.Cli.Commands.Analyze;

public sealed class AnalyzeSettings : CliSettings
{
    [CommandOption("--language <LANGUAGE>")]
    [Description("Required grammar (case-insensitive): agda, bash, c, cpp, csharp, css, embeddedtemplate, go, haskell, html, java, javascript, jsdoc, json, julia, ocaml, ocamltype, php, python, ql, razor, ruby, rust, scala, tsx, typescript, verilog. Applies to all inputs; no auto-detection.")]
    public string? Language { get; set; }

    [CommandArgument(0, "[FILES]")]
    [Description("Files to analyze. Without explicit inputs, redirected stdin is read as text.")]
    public string[] Files { get; set; } = [];

    [CommandOption("--files-from <PATH>")]
    [Description("Read newline-delimited file paths from PATH, or from stdin with '-'.")]
    public string? FilesFrom { get; set; }
}
