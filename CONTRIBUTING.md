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

Analysis belongs in `CodeHealth.Analyzer`, not commands. Preserve the analyzer's .NET Standard compatibility unless a deliberate framework upgrade is approved.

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
| `CodeHealth.Analyzer.Tests` | Reserved for future analyzer behavior; intentionally has no tests yet |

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
