# Development conventions

## Production structure

```text
src/CodeHealth.Analyzer/       Analysis logic; netstandard2.0; no CLI dependencies
src/CodeHealth.Cli/
  Program.cs                   Entry point and Ctrl+C wiring
  Commands/<Feature>/          <Feature>Command and <Feature>Settings
  Input/                       Source resolution and file-access boundary
  Output/                      Text/JSON serialization and rendering
  Errors/                      Stable error catalog, response schema, exit codes
  Infrastructure/              Composition root, Spectre DI adapter, terminal access
```

Keep this lean: add a folder or abstraction for a real responsibility, not an empty application/domain/infrastructure assembly hierarchy. `Directory.Packages.props` owns package versions; `Directory.Build.props` owns shared compiler settings.

## Adding a command

1. Create `Commands/<Feature>/<Feature>Settings.cs`, inheriting `CliSettings`. Settings describe arguments and options; they do not access files or execute work.
2. Create `<Feature>Command.cs`, normally an `AsyncCommand<TSettings>`. Validate the shared output format before doing work (`HasValidFormat`).
3. Register the command in `Infrastructure/CliApplication.cs` and register any services in its composition root. If new options consume values, extend bootstrap format detection/normalization and their tests where necessary.
4. Resolve input through `IInputResolver`, call analysis services, and render through `IResultWriter`. Do not couple one concrete command to another.
5. Propagate the supplied cancellation token to I/O and analysis. Return outcomes; never call `Environment.Exit`.
6. Add unit tests, then process tests for the public syntax, stream separation, JSON contract, and exit code.

Analysis belongs in `CodeHealth.Analyzer`, not commands. Preserve the analyzer's .NET Standard compatibility unless a deliberate framework upgrade is approved. Treat its public API as a reusable package: `ICodeAnalyzer` accepts text, `AnalysisLanguage`, and cancellation; managed results must not expose native handles or CLI models. `AddCodeHealthAnalyzer()` uses DI abstractions and preserves consumer overrides. Direct construction remains supported. Native resources are owned per analysis call; do not share mutable parsers across calls.

`analyze --language <LANGUAGE>` is required and selects a bundled grammar for all inputs; do not infer language from extensions. When adding a language, verify the native grammar on supported platforms, extend `AnalysisLanguage` and any grammar-ID mapping, update CLI help/README, and keep the grammar-loading theory exhaustive. Tree-sitter ERROR/missing nodes are findings (exit 0), not execution errors. Output coordinates use zero-based rows and UTF-16 columns with exclusive ends. Native parsing is synchronous and cannot be interrupted by the current binding; check cancellation around parsing and during traversal.

Files are read through `IInputFileSystem` after resolution. Handle access failures again at read time (files can disappear between checks); render no partial success document. Keep text rendering in Output, and serialize all source results as one versioned JSON response.

## Metrics and language rules

C# function discovery, node counting rules, and conservative refactoring patterns
live in `CodeHealth.Analyzer/Languages/CSharp`. Shared aggregation and threshold
guidance live in `Metrics/CyclomaticComplexity`, `Metrics/ParameterCount`, and
`Metrics/FunctionLineCount`; managed reusable finding and
suggestion contracts live in `Models`. Duplication token extraction lives in
`Languages/CSharp`, with shared matching in `Metrics/Duplication` and managed
report contracts in `Models`; see [the duplication policy](docs/duplication.md).
Do not put grammar node names in renderers
or shared calculators, and do not add a speculative plugin framework.

The [complexity counting policy](docs/cyclomatic-complexity.md),
[parameter-count policy](docs/parameter-count.md), and
[function-line-count policy](docs/function-line-count.md) are measurement contracts.
Parameter-count findings start above the default target of 3, not at 3.
Function body line-count findings start above 30, not at 30; exclude signatures,
outer braces, blank lines and comment-only lines. Nested-function code contributes
to enclosing body length, unlike nested decisions in complexity. CLI analysis JSON
schema version 2 emits only `analysis.metricAvailabilities`, not the singular
availability or per-function lists. Preserve the analyzer library's detailed
availability API for library consumers and text rendering; never guess zeros.
Extend tests under analyzer `Languages/CSharp` and `Metrics` for every
rule, including ambiguous constructs and syntax recovery. When adding a second
metric language, implement its rules, register its capability at the analyzer
boundary, and validate the minimal shared abstractions against it. Other syntax
languages must report unsupported, never zero. Keep decisions in nested
functions separate, while counting nested-function lines in enclosing body length.
Propagate cancellation during discovery/traversal, and
finish managed snapshots before disposing native resources.

Generate metric-specific suggestions from tested evidence. Reuse
`RefactoringSuggestion`, not a central generator mixing metrics. Numeric finding
fields are optional. Conservative fallback guidance is preferable to claims
requiring unavailable semantic information. Add CLI unit/process tests for
additive schema fields, availability, stdout/stderr separation and successful
warning exits. Analysis JSON uses schema version 2; errors retain version 1.
Additive fields are allowed; removing fields or changing existing field meanings
or types requires versioning. Keep CLI serialization policy in Output, not in
analyzer models.

### Duplication workflow

Single-source analysis extracts managed duplication tokens before disposing the
native tree. `DuplicationAnalyzer.Compare` accepts unique source identities and
separate target/reference roles; it performs no I/O. Preserve the existing
`ICodeAnalyzer` API and register the matcher through `AddCodeHealthAnalyzer()`.

The CLI runs comparisons for supplied targets automatically. `--compare-against`
accepts a reference file or recursively discovered C# directory. Discovery belongs
in Input through `IReferenceResolver`/`IInputFileSystem`; commands only orchestrate.
References must not become normal result entries. Normalize/deduplicate paths,
exclude documented build/generated/link entries during directory discovery, and
fail on access errors without partial success output. `.gitignore` support is not
implemented. Unsupported reference-scan languages are argument errors.

Keep token-policy tests in the analyzer suite, discovery/orchestration/rendering
in CLI unit tests, and both comparison scopes in process tests. Cover thresholds,
self-match exclusion, nested functions, recovery, unique-line aggregation, and
search-budget incompleteness. Preserve shifted same-segment matches, but charge
extension, line checks, sequence-key allocation and containment against the
snapshotted work limits; candidate counts alone do not bound repetitive inputs.
Include default-options repetitive-input performance tests, not only reduced-budget
stress fixtures. The additive run-level `duplication` report and
fourth per-source availability entry retain analysis schema version 2. Function
metric availability remains unchanged; internal token snapshots are not serialized.
After comparison, use `DuplicationFindings.Apply` in the analyzer library to create
enriched target snapshots: occurrence-level warnings belong to the innermost
containing function, with `groupId` linking shared evidence. Unowned occurrences
fall back to `analysis.findings`. Preserve unrelated findings, avoid mutating
original/reference snapshots, and replace stale duplication findings on reapplication.
Render warnings with other findings, not again in the shared-group text section.

## Error and terminal boundaries

- Expected failures use `ErrorOr<T>` and cataloged errors. Add stable codes, actionable messages, and hints/targets where useful.
- Exceptions indicate unexpected failures and are translated at the application boundary. Do not leak stack traces by default.
- Raw `Console` access belongs only in `Program.cs` and `SystemTerminal`. Inject `ITerminal` for streams and redirection state; unit tests must not replace global console streams.
- Use injected file access (`IInputFileSystem`) when resolving sources. Avoid catch-all exception handling in input utilities; cancellation is not a read error.
- Use `ResultWriter` for text/JSON results and errors. Escape external Spectre markup. Never write diagnostics to stdout.
- Keep parser failures on the same error contract. `OutputFormatDetection` is a best-effort bootstrap scan, while Spectre validates syntax. `CliArguments` attaches known option values so strict parsing accepts the Unix `--files-from -` convention.

## Tests

| Project | Responsibility |
| --- | --- |
| `CodeHealth.Cli.Tests` | Resolver, rendering, error mapping, bootstrap, command execution and DI utilities |
| `CodeHealth.Cli.IntegrationTests` | Real CLI processes, stdin, stdout/stderr, parser errors and exit codes |
| `CodeHealth.ArchitectureTests` | Assembly dependencies, feature conventions and source guards |
| `CodeHealth.Analyzer.Tests` | Native grammars, syntax/positions, C# function discovery and policy counts, guidance, availability, cancellation, reusable API and DI |

Use xUnit, Shouldly assertions, NSubstitute at boundaries, and seeded Bogus data when varied data adds value. Spectre.Console.Testing is available for rendering tests. Do not generate random data where a simple constant makes the test clearer.

Integration tests copy the built CLI into their output directory and launch it directly through `dotnet`, without a nested build. They redirect stdin, drain output/error concurrently, enforce a timeout, and clean up temporary files. Tests with a non-redirected terminal use the injected terminal boundary; process tests do not assume an interactive developer terminal.

Architecture tests enforce:

- Analyzer independence from CLI/Spectre.
- Input/output/error dependency boundaries.
- Command/settings naming and feature placement.
- No cross-command implementation dependencies.
- No production references to test frameworks.
- No direct console calls outside the boundary or `Environment.Exit` calls.

The last checks are lightweight source guards, not a semantic Roslyn analyzer. They are intentionally documented as such; do not mistake them for complete static enforcement.

```sh
dotnet test CodeHealth.slnx -c Release
dotnet test tests/CodeHealth.Cli.Tests --collect:"XPlat Code Coverage"
dotnet format CodeHealth.slnx --verify-no-changes
```

After native-loading changes, also publish using the README's standalone command
and parse source with the published bundle. Keep native libraries beside the
executable: the binding's custom core-library loader does not reliably search
.NET's single-file extraction directory. The analyzer's host-native-search-path
support remains available to library consumers. Test the extracted archive and
installed command from an unrelated working directory without library-path
overrides. Debug/test output alone does not verify deployment. Only report
platforms actually tested.

## Installer checks

`install.sh` installs or updates published Linux/macOS binaries without invoking
sudo. Keep its RID mapping and asset names aligned with the release workflow.
Changes must preserve checksum verification before extraction, strict flat-archive
validation (regular files only, no traversal or duplicate entries), runtime
validation, and atomic command replacement. Install complete immutable bundles
under `<install-dir>/.codehealth-bundles/` and switch `<install-dir>/codehealth`
with a symlink rename; support migration from a regular executable. Retain old
bundles so running processes remain safe, and remove failed staged bundles.
The installer accepts native-library bundles, not older executable-only archives. Offline tests mock release downloads and platform detection; they
require Python 3, Bash, tar, and a SHA-256 utility:

```sh
bash -n install.sh
python3 -B -m unittest discover -s tests -p test_install_script.py -v
```

These tests do not establish native macOS compatibility or test the live Forgejo
release service. Test real installs against a published release separately.

## Release automation

`.forgejo/workflows/release.yml` runs on pushed `v*` tags and validates the version
before building. Enable Forgejo Actions and use an x64 Linux runner with the
`docker` label and Docker available to launch job containers. The job runs inside
`ghcr.io/catthehacker/ubuntu:act-24.04`, rather than relying on tools installed on
the runner host. This image supplies the action runtimes, shell, archive tools,
and native dependencies (including ICU); setup-dotnet installs the SDK pinned by
`global.json`. Keep the Ubuntu version explicit: moving `act-latest` images can
change or omit required native dependencies.
The job needs network access to ghcr.io, data.forgejo.org, GitHub,
code.forgejo.org, Microsoft's SDK downloads, and NuGet feeds.

Publishing is sequential to limit peak disk usage. After tests, the workflow removes
project `bin`/`obj` directories; after each RID is archived, it removes that RID's
publish output and project build intermediates. Archives include the executable,
all published Tree-sitter native libraries, and LICENSE (not debug symbols).
Only compressed archives accumulate
in `dist/release` for smoke testing and upload. Disk capacity and inode availability
are logged before publishing, with capacity logged again after each RID. The runner
still needs room for the SDK, NuGet cache, all release archives, and one active
publish. If publishing reports `No space left on device`, check both free bytes and
inodes on the runner's workspace/container storage, and reclaim unused runner data
or increase its storage allocation.

Uploads use the automatic `forgejo.token`, which must be allowed to write
repository releases. No personal access token is required. Protect release tags
and restrict who can push them: tagged code runs with this token. The upload step
runs only after Release tests, all six RID publishes, the packaged Linux x64
C#/Python parsing checks for the extracted bundle and installer-created command,
offline installer tests, and checksum generation succeed. Tags with a prerelease
suffix create prereleases. Existing releases are not overwritten automatically;
use a new version tag for a new release.

Only the Linux x64 executable is run by this workflow. Cross-publishing does not
establish native runtime compatibility for ARM64, Windows, or macOS; validate on
those systems before claiming they have been tested. When changing dependencies
or the target RID list, confirm that TreeSitter.DotNet supplies corresponding
native runtime assets. Keep the standalone publish profile self-contained with
managed assemblies bundled and native libraries external
(`IncludeNativeLibrariesForSelfExtract=false`), without trimming or Native AOT.
Do not work around native loading with LD_LIBRARY_PATH or system-installed
Tree-sitter. Linux x64 checks run inside the job container; cross-published
platforms still require native runtime validation.
