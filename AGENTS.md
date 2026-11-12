# Agent guide

This guide applies to the entire repository. Read `README.md` for the public CLI contract and `CONTRIBUTING.md` for development conventions before changing behavior.

## Purpose of project

CodeHealth is an agent-friendly code-health analyzer. The goal is to evaluate code written by humans or AI agents, produce a code-health score, and recommend concrete fixes that improve that score. Both human-readable output and machine-readable automation are important.
Think of the CodeHealth.Analyzer project as also be able to be a standalone nuget package in the future.

## Repository map

```text
CodeHealth.slnx                         Solution containing two production and four test projects
Directory.Build.props                   Shared compiler/build settings
Directory.Packages.props                Central NuGet package versions
src/
  CodeHealth.Analyzer/                  Reusable Tree-sitter syntax/metrics and DI; netstandard2.0
    Languages/CSharp/                  Function discovery, complexity rules and syntax-based patterns
    Metrics/CyclomaticComplexity/      Complexity aggregation and threshold guidance
    Metrics/ParameterCount/            Parameter-count threshold guidance
    Metrics/FunctionLineCount/         Function body line-count threshold guidance
    Metrics/Duplication/               Shared token matching and target/reference aggregation
    Models/                            Managed functions, evidence, findings and shared suggestions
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
    Properties/PublishProfiles/         Self-contained bundle publishing profile
tests/
  CodeHealth.Analyzer.Tests/            Native grammars, parsing, diagnostics/positions, cancellation and DI
  CodeHealth.Cli.Tests/                 Unit tests and injected TestTerminal
  CodeHealth.Cli.IntegrationTests/      Real process tests of the public CLI contract
  CodeHealth.ArchitectureTests/         Dependency and source-convention guards
  Examples/FuzzySearch_Example.cs       Standalone example source; not a solution project or analyzer
```

`bin/`, `obj/`, `artifacts/`, and `TestResults/` are generated/ignored output, not implementation sources. `.forgejo/workflows/release.yml` tests and publishes standalone release archives on version-tag pushes; see CONTRIBUTING.md for runner setup. There is no separate build script; use the .NET commands below.

## Build, run, and validate

Run commands from the repository root. `global.json` pins .NET SDK **10.0.401** with `latestPatch` roll-forward. CLI and tests target .NET 10; the analyzer intentionally targets .NET Standard 2.0.

```sh
dotnet restore CodeHealth.slnx
dotnet build CodeHealth.slnx --no-restore
dotnet test CodeHealth.slnx --no-build --no-restore

# Inspect public syntax.
dotnet run --project src/CodeHealth.Cli -- --help
dotnet run --project src/CodeHealth.Cli -- analyze --help

# Smoke test: syntax inspection succeeds, exit 0.
printf 'print("hello")' | dotnet run --project src/CodeHealth.Cli -- analyze --language python --format json
```

Additional checks:

```sh
dotnet test CodeHealth.slnx -c Release
dotnet test tests/CodeHealth.Cli.Tests --collect:"XPlat Code Coverage"
dotnet format CodeHealth.slnx --verify-no-changes
```

Build before using `--no-build`, especially for integration tests: their build target copies the CLI and dependencies into the test output's `cli/` directory. The tests launch that copy via `dotnet`, not a nested build.

All four test projects contain tests. Analyzer tests exercise every advertised native grammar; CLI process tests exercise the public command. Test counts change as the project grows.

Publish a standalone executable with an explicit runtime identifier:

```sh
dotnet publish src/CodeHealth.Cli -c Release -r linux-x64 \
  -p:PublishProfile=Standalone -o artifacts/linux-x64
./artifacts/linux-x64/codehealth --version
```

The profile is self-contained with managed assemblies bundled, without trimming or Native AOT. Publish separately for each RID. Native Tree-sitter libraries are published beside the executable, not extracted at startup; keep the complete bundle together. Release archives include the executable, all native libraries, and LICENSE. The Linux/macOS installer validates and installs private bundles under `<install-dir>/.codehealth-bundles/`, atomically switching a `codehealth` symlink after runtime checks; failed updates preserve the existing installation and old bundles are retained for running processes. This is not currently packaged as a .NET tool.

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

- `analyze` requires `--language <LANGUAGE>` (case-insensitive enum names; see README/help). It selects one grammar for all inputs without language detection or extension checks.
- Positional files or `--files-from <PATH>` select explicit input. Combining those two modes is an error.
- Explicit input takes precedence over redirected stdin; sources are not silently merged.
- `--files-from -` reads newline-delimited **paths** from redirected stdin.
- Without explicit input, redirected stdin is source **text**. Without redirection, return `input.required`; never prompt or wait on terminal input.
- Empty/whitespace-only source text and empty manifests are errors. Empty source files are valid input.
- Manifest entries preserve spaces and ignore only empty lines. Relative paths resolve against the working directory, not the manifest directory.
- No built-in glob expansion, manifest comments, shell execution, or NUL-delimited format. Use `--` for positional paths starting with `-`; use attached values for option values starting with `--`.
- Files are checked for readability without buffering their entire contents, then read/parsed individually through `IInputFileSystem`. Stdin text, manifest path lists, and returned syntax trees/results are buffered.

### Output and errors

- stdout contains results only, except explicit help/version output. Errors and future diagnostics/progress belong on stderr.
- Text is the default. `--format json` emits one JSON document on the relevant stream, including parser errors. Help/version remain human-readable.
- Error JSON uses `schemaVersion: 1` and an `errors` array with `code`, `message`, and optional `target`/`hint`. Schema version and error codes are machine contracts; absent optional fields are omitted.
- No banners, prompts, or animations. Redirected output must not contain generated ANSI styling; honor `NO_COLOR` on terminals too.
- Escape externally supplied text before Spectre markup rendering.
- Analysis results contain syntax trees, Tree-sitter ERROR/missing nodes, metric availability and functions. C# cyclomatic complexity uses `csharp-syntax-v1` (see `docs/cyclomatic-complexity.md`), default target 5, and metric-specific refactoring suggestions. Other syntax languages report unsupported; damaged C# regions report incomplete, never zero.
- C# parameter count uses `csharp-parameter-count-v1` (see `docs/parameter-count.md`), default target 3, with findings only above 3. CLI JSON has a single `analysis.metricAvailabilities` list for all metrics, without singular or per-function availability fields. The analyzer library retains detailed availability for consumers and text output. Omitted anonymous-method parameter lists are unavailable, not zero.
- C# function body line count uses `csharp-function-line-count-v1` (see `docs/function-line-count.md`), default target 30, with findings only above 30. `metrics.functionLineCount` excludes signatures, constructor initializers, outer braces, blank lines and comment-only lines; nested-function code contributes to enclosing body length and is also measured separately. The CLI's analysis-level availability list covers all four metrics (including duplication token extraction); function-specific limitations remain in the library API and text output.
- C# duplication uses `csharp-token-duplication-v1` (see `docs/duplication.md`): exact tokens ignoring comments/external formatting, minimum 50 tokens and 5 code-bearing lines per occurrence. Runs within/across targets by default; optional `--compare-against <PATH>` adds a reference file or recursive C# directory. Reference-only matches are not findings. Discovery excludes documented build/generated/link entries, does not read `.gitignore`, and fails on access errors without partial results. The additive run-level `duplication` report contains coverage, groups/locations and target-only unique-line summaries. `DuplicationFindings.Apply` projects occurrence warnings into the innermost target function's `findings` (or source-level `analysis.findings` when unowned), using `groupId` to link shared evidence; preserve unrelated findings and do not mutate original/reference snapshots. Damaged syntax or the candidate/work budgets yield incomplete coverage, not a complete zero. Default `MaximumMatchingWork` is 1,000,000 units per matching/consolidation phase, bounding extension, row checks, sequence-key work and containment; retain shifted same-segment correctness and test repetitive inputs with default options. Other languages report unsupported; explicit reference scopes currently require C#.
- Findings (including metric warnings) are successful results on stdout, not execution errors or compiler diagnostics. Analysis JSON uses `schemaVersion: 2` and a `results` array (error JSON remains version 1); additive fields are permitted and consumers must ignore unknown fields. Positions are zero-based rows/UTF-16 columns with exclusive ends.
- Exit codes: **0** success/help/version (including syntax findings); **1** execution failure; **2** invalid arguments/input; **3** input access failure; **130** cancellation.

New value-taking options may require changes in both `CliArguments` and `OutputFormatDetection` so parser errors still honor JSON output. Spectre remains the syntax validator; bootstrap detection is only best-effort.

## Implementation and test workflow

- For a new command, add `Commands/<Feature>/<Feature>Command.cs` and `<Feature>Settings.cs`; inherit settings from `CliSettings`, normally use `AsyncCommand<TSettings>`, and register the command/services in `Infrastructure/CliApplication.cs`.
- Validate `HasValidFormat` before reading input or doing work.
- Keep grammar knowledge in `Languages/<Language>`, shared metric aggregation/guidance in `Metrics/<Metric>` (including `CyclomaticComplexity`, `ParameterCount`, and `FunctionLineCount`), and managed reusable findings/suggestions in `Models`. Document and test counting-policy changes, nested boundaries, and incomplete recovery. Do not make semantic safety claims from syntax evidence.
- Put parser/rule/scoring behavior and its tests in the analyzer projects. Keep CLI tests focused on orchestration and presentation. Register analysis via `AddCodeHealthAnalyzer()`; keep `ICodeAnalyzer` usable without DI. Native parsing cannot be interrupted by the current binding; check cancellation before/after parsing and during traversal. Test standalone publishing after native-loading changes.
- Use xUnit and Shouldly. Use NSubstitute at boundaries, seeded Bogus only when varied data helps, and Spectre.Console.Testing for rendering where appropriate.
- Cover changed behavior with unit tests; add process tests for public syntax, stdin behavior, stream separation, JSON schemas, and exit codes.
- Architecture tests use NetArchTest plus lightweight source guards. The guards are not a semantic Roslyn analyzer; passing them does not establish complete architectural correctness.
- Keep dependencies centrally versioned in `Directory.Packages.props`; project `PackageReference` entries omit versions.
- Shared settings enable nullable references, implicit usings, latest C#, deterministic builds, and warnings as errors.
- Follow `.editorconfig`: UTF-8, LF, final newline, spaces; four-space default/C# indentation and two spaces for project XML/JSON/YAML.
- Update `README.md` and `CONTRIBUTING.md` when behavior or conventions change, and keep this guide consistent with the implementation.
- Run the relevant checks and report what actually passed or was blocked. Do not fix unrelated behavior as part of a focused task.
