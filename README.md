# CodeHealth

An agent-friendly code health analyzer CLI foundation. **Analysis and scoring are not implemented yet.** Valid `analyze` input currently returns `analysis.not_implemented` on stderr with exit code 1; it never reports a fabricated result.

## Requirements and development

- .NET SDK 10.0.401 (pinned in `global.json`, with patch roll-forward).
- The CLI and tests target .NET 10. The analyzer library intentionally targets .NET Standard 2.0.

```sh
dotnet restore CodeHealth.slnx
dotnet build CodeHealth.slnx
dotnet test CodeHealth.slnx
dotnet run --project src/CodeHealth.Cli -- --help
dotnet run --project src/CodeHealth.Cli -- analyze --help
```

## Input

Examples below assume a published `codehealth` executable on your PATH:

```sh
# Explicit files; shell expansion is the shell's responsibility.
codehealth analyze src/Foo.cs src/Bar.cs --format json

# Newline-delimited paths from a manifest, or from another tool.
codehealth analyze --files-from paths.txt --format json
rg --files -g '*.cs' | codehealth analyze --files-from - --format json

# With no explicit file mode, redirected stdin is treated as text content.
rg 'TODO' src/ | codehealth analyze --format json
printf 'public class Example {}' | codehealth analyze --format json
```

Input precedence:

1. File arguments or `--files-from` select an explicit input mode.
2. Otherwise, `Console.IsInputRedirected` selects text from stdin.
3. Otherwise, return `input.required`; never prompt or wait for terminal input.

Explicit files and `--files-from` cannot be combined. Explicit inputs take precedence over redirected stdin, rather than silently merging sources. `--files-from -` requires redirected stdin and interprets it as **paths**, not source text. Empty/whitespace-only text and empty manifests are errors. Empty source files are accepted.

Manifest lines preserve spaces, omit newline delimiters, and ignore empty lines. Paths are relative to the current working directory, not the manifest's directory. There is no glob expansion, comment syntax, shell execution, or NUL-delimited format. Use `--` before positional paths beginning with `-`. For an option value beginning with `--`, use the attached form, e.g. `--files-from=--my-manifest`.

Files are checked for readability without buffering all source files. Redirected text is currently buffered in memory; streaming large stdin content is a future enhancement. A manifest also buffers its list of paths.

## Output and exit contract

- **stdout:** results only; help/version are explicit informational output.
- **stderr:** errors and any future progress/diagnostics.
- `--format text` is the default. `--format json` produces one JSON document on the appropriate stream, including argument/parser errors.
- Help/version remain human-readable, even with a format option.
- No banners, prompts, or animations. Redirected output has no generated ANSI styling. `NO_COLOR` disables styling on terminals too.
- External text is escaped before Spectre markup rendering.

Example JSON error on stderr:

```json
{"schemaVersion":1,"errors":[{"code":"input.file_not_found","message":"The input file does not exist.","target":"src/Missing.cs","hint":"Check the path and try again."}]}
```

`schemaVersion` and error `code` are machine contracts. Human messages may improve over time. Optional `target` and `hint` fields are omitted when absent. Internal exceptions do not expose stack traces or exception details.

| Exit | Meaning |
| --- | --- |
| 0 | Successful execution, including help/version |
| 1 | Execution failure, including the current not-implemented outcome |
| 2 | Invalid arguments or input |
| 3 | File/input access failure |
| 130 | User cancellation (Ctrl+C) |

Example agent invocation:

```sh
codehealth analyze src/Foo.cs --format json >result.json 2>errors.json
status=$?
```

Scoring and score-threshold exit behavior will be designed when analysis exists.

## Standalone publishing

The publish profile creates a self-contained single-file executable without trimming or Native AOT. Specify the runtime explicitly:

```sh
dotnet publish src/CodeHealth.Cli -c Release -r linux-x64 \
  -p:PublishProfile=Standalone -o artifacts/linux-x64
./artifacts/linux-x64/codehealth --version
```

Use another supported RID, such as `linux-arm64`, `win-x64`, or `osx-arm64`, for other targets. Each target needs its own published executable; this is not a .NET tool package. Native runtime libraries are bundled and extracted by .NET at startup, which requires a writable extraction location (configurable with `DOTNET_BUNDLE_EXTRACT_BASE_DIR`). Debug symbols from referenced projects may also appear in the publish directory and are not required to run the executable.

## Structure and tests

See [CONTRIBUTING.md](CONTRIBUTING.md) for command conventions, boundaries, and the test strategy.
