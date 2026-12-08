# CodeHealth

An agent-friendly code health analyzer. `analyze` inspects source syntax using an explicitly selected Tree-sitter grammar and returns a syntax tree plus error/missing-node locations. For C#, it also measures function cyclomatic complexity, parameter count, and body line count, recommending refactorings above default targets of **5**, **3**, and **30**, respectively. C# analysis also detects exact token-based code duplication within and across supplied inputs, with optional comparison against an existing file or codebase. Overall health scores and semantic analysis are not implemented.

## Install or update (Linux and macOS)

Download and inspect the installer, then run it with Bash:

```sh
curl -fsSL https://raw.githubusercontent.com/chrisahx/codehealth/main/install.sh -o install.sh
bash install.sh
```

It installs the latest stable release with a command at `~/.local/bin/codehealth`;
rerun it to update. The command is a symlink to a complete, private bundle under
`~/.local/bin/.codehealth-bundles/`. Linux and macOS on x64 and ARM64 are supported. Add `~/.local/bin` to
your `PATH` if needed. No sudo or .NET installation is required.

```sh
bash install.sh --version v1.2.3              # Pin a release (or prerelease tag).
bash install.sh --install-dir "$HOME/bin"   # Choose another writable directory.
```

The installer requires Bash, curl, tar, and `sha256sum` (Linux) or `shasum`
(macOS). It verifies the archive against the release's `SHA256SUMS` before
validating the new bundle with `--version` and C# analysis, then atomically
replacing the command. Existing single-binary installations are migrated automatically.
Failed updates leave the previous command intact. Older bundles are retained so
running processes can keep using them; unused bundles may be removed manually
from `.codehealth-bundles/` (never remove the bundle targeted by `codehealth`).
With `--install-dir`, both the command and private bundle directory live under
that directory. Releases must use the native-library bundle layout described below;
older executable-only archives are rejected. These checksums detect corruption, not a
compromised release server. A published release must exist before installation
can succeed; if only prereleases are available, specify a tag with `--version`.
Other platforms can download archives from [GitHub Releases](https://github.com/chrisahx/codehealth/releases).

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
codehealth analyze src/Foo.cs src/Bar.cs --language csharp --format json

# Newline-delimited paths from a manifest, or from another tool.
codehealth analyze --files-from paths.txt --language csharp --format json
rg --files -g '*.cs' | codehealth analyze --files-from - --language csharp --format json

# With no explicit file mode, redirected stdin is treated as text content.
cat example.py | codehealth analyze --language python
printf 'console.log("hello");' | codehealth analyze --language javascript --format json
```

Input precedence:

1. File arguments or `--files-from` select an explicit input mode.
2. Otherwise, `Console.IsInputRedirected` selects text from stdin.
3. Otherwise, return `input.required`; never prompt or wait for terminal input.

Explicit files and `--files-from` cannot be combined. Explicit inputs take precedence over redirected stdin, rather than silently merging sources. `--files-from -` requires redirected stdin and interprets it as **paths**, not source text. Empty/whitespace-only text and empty manifests are errors. Empty source files are accepted.

Manifest lines preserve spaces, omit newline delimiters, and ignore empty lines. Paths are relative to the current working directory, not the manifest's directory. There is no glob expansion, comment syntax, shell execution, or NUL-delimited format. Use `--` before positional paths beginning with `-`. For an option value beginning with `--`, use the attached form, e.g. `--files-from=--my-manifest`.

Files are checked for readability during resolution, then read and parsed one at a time. Each source is buffered for parsing; results and syntax trees are retained until the complete response is written. Redirected text and manifest path lists are also buffered.

## Language and syntax inspection

`--language <LANGUAGE>` is required, case-insensitive, and applies to every input. Supported values:

```text
agda bash c cpp csharp css embeddedtemplate go haskell html java javascript
jsdoc json julia ocaml ocamltype php python ql razor ruby rust scala tsx
typescript verilog
```

These select the grammars bundled with `TreeSitter.DotNet`. There is no filename-based detection or mismatch validation: source is parsed using the requested grammar, even if it is written in another language. Tree-sitter may recover with ERROR/missing nodes, or accept the source. Syntax findings are successful analysis results (exit 0), not compiler errors or language-identification guarantees.

Text output includes the source, language, syntax tree S-expression, and syntax findings. JSON emits one document with `schemaVersion: 2` and a `results` array. Each entry has `source` (path or `stdin`), canonical lowercase `language`, and `analysis` containing `syntaxTree`, `hasErrors`, and `diagnostics`. Each diagnostic contains `nodeType`, `isMissing`, and `start`/`end` positions (`row`, `column`). Positions are zero-based, columns count UTF-16 code units, and end positions are exclusive. Diagnostics describe Tree-sitter error/missing nodes, not generated compiler messages.

Cancellation is checked around the synchronous native parse and during traversal; the binding does not support interrupting an in-progress native parse.

### C# cyclomatic complexity

C# executable functions start at 1. Decisions include `if`, loops, `catch`, `?:`,
`&&`/`||`, switch alternatives and guards, and pattern `and`/`or`. Shared switch
bodies count once; default-only sections and unguarded discard arms add nothing.
Nested functions are measured separately. `else`, `try`, `finally`, null
coalescing and conditional access do not add decisions. This is named policy
`csharp-syntax-v1`, not compiler-derived control-flow analysis. See the
[full counting policy and result contract](docs/cyclomatic-complexity.md) for
examples, naming conventions, and recovery rules.

JSON retains the syntax fields and adds `metricAvailabilities` and `functions` to
`analysis`. Availability is `supported`, `unsupported` (other syntax languages),
or `incomplete` (C# syntax recovery). Damaged functions have empty metrics and an
explanation, not a misleading zero; unaffected functions are still measured.
Supported C# with no executable functions has an empty function list.

An illustrative function result (decision evidence omitted here):

```json
{
  "name": "Pricing.GetPrice",
  "kind": "method",
  "start": { "row": 4, "column": 4 },
  "end": { "row": 14, "column": 5 },
  "status": "supported",
  "metrics": { "cyclomaticComplexity": 3, "parameterCount": 2, "functionLineCount": 7 },
  "findings": []
}
```

Above 5, functions receive a `complexity.cyclomatic` warning with value, target,
and deterministic suggestions. Simple literal mappings and exact repeated
conditional bodies can support specific, conditional advice; otherwise guidance
recommends reviewing meaningful responsibilities and testing affected paths.
Guard clauses and named predicates can improve readability without reducing
complexity; replacing an if chain with a switch is not a guaranteed reduction.
Text output includes function ranges, measurements, warnings and suggestions.
Findings stay on stdout and return exit **0**, not a threshold failure.

Analysis schema version 2 keeps a single `analysis.metricAvailabilities` list.
It removes version 1's singular `analysis.metricAvailability` and repeated
`functions[].metricAvailabilities`. Consumers must ignore unknown additive fields.
Error responses remain schema version 1.

### C# parameter count

Functions also report `metrics.parameterCount`, counting explicitly declared
parameters, including optional, `params`, and modifier parameters once each.
Nested functions are measured separately. The default target is **3**: three
parameters produce **no finding**; four or more emit a `design.parameter-count`
warning with conditional refactoring advice inspired by Clean Code.

This uses the existing executable-function scope, not declaration-only members
or primary constructors. Accessors and top-level units have zero explicitly
declared function parameters; indexer declaration parameters are outside this
increment. Anonymous methods omitting their parameter list report an unavailable
count, never a guessed zero. See the [full counting policy](docs/parameter-count.md)
for details and recovery rules.

`analysis.metricAvailabilities` is the only availability list in CLI JSON and
lists file-level availability for all four metrics (including duplication token extraction). It does not guarantee that
every function has every measurement: omitted anonymous parameter lists omit
`parameterCount`, and damaged functions retain empty metrics with a function
explanation. Other languages report unsupported. Text output and the analyzer
library retain function-specific availability explanations. Warnings remain
successful results on stdout (exit **0**).

### C# function body line count

Functions also report `metrics.functionLineCount`, counting physical lines with
body code. Signatures, attributes, constructor initializers, outer function
braces, blank lines, and comment-only lines are excluded. Nested block braces
and occupied multiline literal rows count. Nested functions contribute their
lines to the enclosing body's length and are also measured separately.

The default target is **30**: 30 lines produce no finding; 31 or more emit a
`maintainability.function-line-count` warning with conditional guidance to review
responsibilities and consider extracting cohesive operations. This is a
formatting-sensitive review guideline, not a correctness rule. Empty bodies
count as zero; expression bodies measure only the expression.

This uses policy `csharp-function-line-count-v1` and the existing executable
function scope. Availability is reported alongside the existing metrics; other
languages are unsupported and damaged functions have no guessed measurements.
Text displays the measurement and warnings. Findings remain successful results
on stdout (exit **0**). See the [full counting policy](docs/function-line-count.md).

### C# duplicated code

Duplication runs automatically within and between supplied targets. Matches require
at least **50 identical tokens** spanning **5 code-bearing lines** per occurrence.
Comments and external formatting are ignored; identifiers and literals remain
significant. Nested functions are checked separately. This is exact syntax matching,
not detection of renamed or approximately similar code.

Use `--compare-against <PATH>` to evaluate targets against a reference file or directory:

```sh
codehealth analyze NewService.cs --compare-against ExistingService.cs --language csharp
codehealth analyze NewService.cs --compare-against ./src --language csharp --format json
```

Only targets receive normal analysis results. References provide duplicate locations;
unrelated reference-to-reference matches are not reported. Explicit reference files
have no extension check. Directories discover `.cs` files recursively, excluding
`.git`, `bin`, `obj`, discovered symlinks and generated filenames (`.g.cs`, `.g.i.cs`,
`.generated.cs`, `.designer.cs`). `.gitignore` is not read. No repository is scanned
unless requested, and no previous-run index is consulted.

JSON adds a top-level `duplication` report with availability, groups/occurrences,
and target-only summaries. Affected target functions also receive
`maintainability.duplication` warnings in their `findings`, with an occurrence
location, refactoring suggestions, and `groupId` linking to the shared group.
Top-level code uses its top-level function; unmatched function ownership falls
back to source-level `analysis.findings`. Reference files do not receive warnings.
Percentages count unique duplicated target code-bearing
lines divided by eligible target lines. Unsupported or empty measurements omit
unavailable values rather than guessing. Syntax recovery or the candidate/search-work
budgets can make comparison coverage incomplete. Work limits cover token extension,
line checks, sequence-key construction and group containment, keeping repetitive
inputs from causing unbounded repeated matching work. Findings remain exit **0**;
unreadable references fail with exit **3** and no partial result.
See the [full policy, discovery rules, and library API](docs/duplication.md).
For a runnable demonstration, analyze
`src/CodeHealth.Analyzer/Examples/BadDuplicationExample.cs`.

### Using the analyzer library

`CodeHealth.Analyzer` targets .NET Standard 2.0 and has no CLI or terminal dependencies. Native Tree-sitter runtime assets and grammars are transitive package dependencies; supported platforms are Windows, Linux, and macOS on the architectures provided by `TreeSitter.DotNet` (not a pure-managed or browser implementation).

```csharp
using CodeHealth.Analyzer;
using Microsoft.Extensions.DependencyInjection;

services.AddCodeHealthAnalyzer(); // ICodeAnalyzer; safe to register more than once
// Resolve ICodeAnalyzer from your application's service provider.

// DI is optional:
ICodeAnalyzer analyzer = new TreeSitterCodeAnalyzer();
var result = analyzer.Analyze("print('hello')", AnalysisLanguage.Python);
```

Registration preserves an existing `ICodeAnalyzer` registration. The default service creates/disposes native resources per call; returned models do not retain native handles. Configure targets through `new TreeSitterCodeAnalyzer(new AnalyzerOptions { CyclomaticComplexityTarget = 5, ParameterCountTarget = 3, FunctionLineCountTarget = 30 })`, or register an `AnalyzerOptions` instance with DI. Complexity targets must be positive; parameter-count and function-line-count targets may be zero or greater. Construction snapshots all three targets, so the analyzer remains safe for concurrent calls. There is no CLI threshold override yet.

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
| 1 | Execution failure |
| 2 | Invalid arguments or input |
| 3 | File/input access failure |
| 130 | User cancellation (Ctrl+C) |

Example agent invocation:

```sh
codehealth analyze src/Foo.cs --language csharp --format json >result.json 2>errors.json
status=$?
```

Overall scoring and threshold-based failure exit codes are not part of this increment.

## Standalone publishing

The publish profile bundles managed assemblies and .NET into a self-contained
executable, with native Tree-sitter libraries alongside it. No trimming or Native
AOT is used. Specify the runtime explicitly:

```sh
dotnet publish src/CodeHealth.Cli -c Release -r linux-x64 \
  -p:PublishProfile=Standalone -o artifacts/linux-x64
./artifacts/linux-x64/codehealth --version
```

Use another supported RID, such as `linux-arm64`, `win-x64`, or `osx-arm64`, for
other targets. Each target needs its own bundle; this is not a .NET tool package.
Keep the executable and all published native libraries together in the same
directory (`libtree-sitter*.so` on Linux, `libtree-sitter*.dylib` on macOS,
`tree-sitter*.dll` on Windows). They come from the NuGet dependencies; users do
not install Tree-sitter separately. Native libraries are not extracted at startup.
Debug symbols from referenced projects may also appear in the publish directory
and are not required to run the executable.

### GitHub releases

Push a version tag such as `v1.2.3` (or `v1.2.3-rc.1` for a prerelease) to run
[the release workflow](.github/workflows/release.yml). It tests the solution,
then creates a GitHub release with standalone CLI archives for Linux, Windows,
and macOS on x64 and ARM64, plus `SHA256SUMS`. Windows assets use `.zip`; Linux
and macOS assets use `.tar.gz` and preserve the executable bit. Each archive
contains the executable, native libraries, and license; no .NET installation is
required. For manual installation, extract and keep the complete bundle together,
then add its directory to PATH rather than copying just the executable.

```sh
git tag v1.2.3
git push origin v1.2.3
```

The workflow smoke-tests both the extracted Linux x64 bundle and an installer-created
command, including native C# and Python parsing without library-path overrides. Other targets are cross-published, not executed on the release runner.
See [release runner setup](CONTRIBUTING.md#release-automation) for prerequisites.

## Structure and tests

See [CONTRIBUTING.md](CONTRIBUTING.md) for command conventions, boundaries, and the test strategy.
