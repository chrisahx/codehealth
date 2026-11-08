# Agent guide

This guide applies to the entire repository. Read `README.md` for the public CLI contract and `CONTRIBUTING.md` for development conventions before changing behavior.

## Purpose of project

CodeHealth is an agent-friendly code-health analyzer. The goal is to evaluate code written by humans or AI agents, produce a code-health score, and recommend concrete fixes that improve that score. Both human-readable output and machine-readable automation are important.

## Repository map

```text
CodeHealth.slnx                         Solution containing two production and four test projects
Directory.Build.props                   Shared compiler/build settings
Directory.Packages.props                Central NuGet package versions
src/
  CodeHealth.Analyzer/                  Analysis library; netstandard2.0; currently no implementation
  CodeHealth.Cli/                       net10.0 executable; assembly/executable name: codehealth
    Program.cs                          Process entry point and Ctrl+C wiring
    Commands/Analyze/                   AnalyzeCommand and AnalyzeSettings
    Commands/CliSettings.cs             Shared --format option
    Input/                              Input models, resolver, file-access abstraction
    Output/                             Result/error text and JSON rendering
    Errors/                             Error catalog, response schema, exit-code mapping
    Infrastructure/                     Composition root and argument bootstrap helpers
      DependencyInjection/              Microsoft DI adapter for Spectre
      Terminal/                         Terminal/stream abstraction and Spectre console setup
    Properties/PublishProfiles/         Standalone single-file publishing profile
tests/
  CodeHealth.Analyzer.Tests/            Reserved for analyzer tests; currently no test cases
  CodeHealth.Cli.Tests/                 Unit tests and injected TestTerminal
  CodeHealth.Cli.IntegrationTests/      Real process tests of the public CLI contract
  CodeHealth.ArchitectureTests/         Dependency and source-convention guards
  Examples/FuzzySearch_Example.cs       Standalone example source; not a solution project or analyzer
```

`bin/`, `obj/`, `artifacts/`, and `TestResults/` are generated/ignored output, not implementation sources. There is currently no checked-in CI workflow or separate build script; use the .NET commands below.

## Build, run, and validate

Run commands from the repository root. `global.json` pins .NET SDK **10.0.401** with `latestPatch` roll-forward. CLI and tests target .NET 10; the analyzer intentionally targets .NET Standard 2.0.

```sh
dotnet restore CodeHealth.slnx
dotnet build CodeHealth.slnx --no-restore
dotnet test CodeHealth.slnx --no-build --no-restore

# Inspect public syntax.
dotnet run --project src/CodeHealth.Cli -- --help
dotnet run --project src/CodeHealth.Cli -- analyze --help

# Smoke test: currently an intentional error, exit 1, not an analysis result.
printf 'public class Example {}' | dotnet run --project src/CodeHealth.Cli -- analyze --format json
```

Additional checks:

```sh
dotnet test CodeHealth.slnx -c Release
dotnet test tests/CodeHealth.Cli.Tests --collect:"XPlat Code Coverage"
dotnet format CodeHealth.slnx --verify-no-changes
```

Build before using `--no-build`, especially for integration tests: their build target copies the CLI and dependencies into the test output's `cli/` directory. The tests launch that copy via `dotnet`, not a nested build.

The initial baseline passes 47 CLI unit tests, 13 process tests, and 7 architecture tests. The analyzer test project reports no tests; this is expected until analyzer behavior is added. Test counts will change as the project grows.

Publish a standalone executable with an explicit runtime identifier:

```sh
dotnet publish src/CodeHealth.Cli -c Release -r linux-x64 \
  -p:PublishProfile=Standalone -o artifacts/linux-x64
./artifacts/linux-x64/codehealth --version
```

The profile is self-contained and single-file, without trimming or Native AOT. Publish separately for each RID. Native libraries are extracted at startup and require a writable extraction location (`DOTNET_BUNDLE_EXTRACT_BASE_DIR` can configure it). This is not currently packaged as a .NET tool.

## Architecture and boundaries

The intended dependency direction is **CLI → Analyzer**, never Analyzer → CLI. Analysis logic belongs in `src/CodeHealth.Analyzer`, not in commands or renderers. Preserve its .NET Standard 2.0 compatibility unless a framework change is explicitly agreed.

Keep these boundaries:

- Commands orchestrate; settings describe arguments/options only and must not perform I/O or analysis.
- Resolve input through `IInputResolver` and its injected `IInputFileSystem` boundary.
- Render through `IResultWriter`; keep analysis models independent of Spectre and terminal rendering.
- Raw `Console` access belongs only in `Program.cs` and `SystemTerminal`. Inject `ITerminal` elsewhere. Do not replace global console streams in unit tests.
- Expected failures use cataloged errors and `ErrorOr<T>`. Unexpected exceptions are translated at the application boundary without exposing internal details or stack traces.
- Propagate cancellation through I/O and future analysis; do not turn cancellation into a read failure.
- Never call `Environment.Exit`; return exit codes.
- Input must not depend on Commands or Output; Output must not depend on Commands or Input; Errors must not depend on Commands or Infrastructure.
- Avoid cross-command implementation dependencies and production references to test libraries.
- Add abstractions for real responsibilities; do not introduce speculative layers or empty domain/application/infrastructure assemblies.

## Public CLI contracts to preserve

### Input

- Positional files or `--files-from <PATH>` select explicit input. Combining those two modes is an error.
- Explicit input takes precedence over redirected stdin; sources are not silently merged.
- `--files-from -` reads newline-delimited **paths** from redirected stdin.
- Without explicit input, redirected stdin is source **text**. Without redirection, return `input.required`; never prompt or wait on terminal input.
- Empty/whitespace-only source text and empty manifests are errors. Empty source files are valid input.
- Manifest entries preserve spaces and ignore only empty lines. Relative paths resolve against the working directory, not the manifest directory.
- No built-in glob expansion, manifest comments, shell execution, or NUL-delimited format. Use `--` for positional paths starting with `-`; use attached values for option values starting with `--`.
- Files are checked for readability without buffering their entire contents. Stdin text and manifest path lists are currently buffered.

### Output and errors

- stdout contains results only, except explicit help/version output. Errors and future diagnostics/progress belong on stderr.
- Text is the default. `--format json` emits one JSON document on the relevant stream, including parser errors. Help/version remain human-readable.
- Error JSON uses `schemaVersion: 1` and an `errors` array with `code`, `message`, and optional `target`/`hint`. Schema version and error codes are machine contracts; absent optional fields are omitted.
- No banners, prompts, or animations. Redirected output must not contain generated ANSI styling; honor `NO_COLOR` on terminals too.
- Escape externally supplied text before Spectre markup rendering.
- Exit codes: **0** success/help/version; **1** execution failure (including not implemented); **2** invalid arguments/input; **3** input access failure; **130** cancellation.

New value-taking options may require changes in both `CliArguments` and `OutputFormatDetection` so parser errors still honor JSON output. Spectre remains the syntax validator; bootstrap detection is only best-effort.

## Implementation and test workflow

- For a new command, add `Commands/<Feature>/<Feature>Command.cs` and `<Feature>Settings.cs`; inherit settings from `CliSettings`, normally use `AsyncCommand<TSettings>`, and register the command/services in `Infrastructure/CliApplication.cs`.
- Validate `HasValidFormat` before reading input or doing work.
- Put future parser/rule/scoring behavior and its tests in the analyzer projects. Keep CLI tests focused on orchestration and presentation.
- Use xUnit and Shouldly. Use NSubstitute at boundaries, seeded Bogus only when varied data helps, and Spectre.Console.Testing for rendering where appropriate.
- Cover changed behavior with unit tests; add process tests for public syntax, stdin behavior, stream separation, JSON schemas, and exit codes.
- Architecture tests use NetArchTest plus lightweight source guards. The guards are not a semantic Roslyn analyzer; passing them does not establish complete architectural correctness.
- Keep dependencies centrally versioned in `Directory.Packages.props`; project `PackageReference` entries omit versions.
- Shared settings enable nullable references, implicit usings, latest C#, deterministic builds, and warnings as errors.
- Follow `.editorconfig`: UTF-8, LF, final newline, spaces; four-space default/C# indentation and two spaces for project XML/JSON/YAML.
- Update `README.md` and `CONTRIBUTING.md` when behavior or conventions change, and keep this guide consistent with the implementation.
- Run the relevant checks and report what actually passed or was blocked. Do not fix unrelated behavior as part of a focused task.
