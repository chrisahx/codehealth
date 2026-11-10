# CodeHealth

An agent-friendly code health analyzer. `analyze` inspects source syntax using an explicitly selected Tree-sitter grammar and returns a syntax tree plus error/missing-node locations. For C#, it also measures function cyclomatic complexity and parameter count, recommending refactorings above default targets of **5** and **3**, respectively. Overall health scores and semantic analysis are not implemented.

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

Text output includes the source, language, syntax tree S-expression, and syntax findings. JSON emits one document with `schemaVersion: 1` and a `results` array. Each entry has `source` (path or `stdin`), canonical lowercase `language`, and `analysis` containing `syntaxTree`, `hasErrors`, and `diagnostics`. Each diagnostic contains `nodeType`, `isMissing`, and `start`/`end` positions (`row`, `column`). Positions are zero-based, columns count UTF-16 code units, and end positions are exclusive. Diagnostics describe Tree-sitter error/missing nodes, not generated compiler messages.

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

JSON retains the syntax fields and adds `metricAvailability` and `functions` to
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
  "metrics": { "cyclomaticComplexity": 3, "parameterCount": 2 },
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

Schema version 1 permits additive fields; consumers must ignore unknown fields.
Existing fields' types and meanings remain unchanged.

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

`analysis.metricAvailabilities` lists availability for both metrics. The existing
singular `metricAvailability` still describes cyclomatic complexity. Function
`metricAvailabilities` explains metric-specific limitations. Other languages
report unsupported; damaged functions retain empty metrics. Text displays both
measurements. Warnings remain successful results on stdout (exit **0**).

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

Registration preserves an existing `ICodeAnalyzer` registration. The default service creates/disposes native resources per call; returned models do not retain native handles. Configure targets through `new TreeSitterCodeAnalyzer(new AnalyzerOptions { CyclomaticComplexityTarget = 5, ParameterCountTarget = 3 })`, or register an `AnalyzerOptions` instance with DI. Complexity targets must be positive; parameter-count targets may be zero or greater. Construction snapshots both targets, so the analyzer remains safe for concurrent calls. There is no CLI threshold override yet.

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

The publish profile creates a self-contained single-file executable without trimming or Native AOT. Specify the runtime explicitly:

```sh
dotnet publish src/CodeHealth.Cli -c Release -r linux-x64 \
  -p:PublishProfile=Standalone -o artifacts/linux-x64
./artifacts/linux-x64/codehealth --version
```

Use another supported RID, such as `linux-arm64`, `win-x64`, or `osx-arm64`, for other targets. Each target needs its own published executable; this is not a .NET tool package. Native runtime libraries are bundled and extracted by .NET at startup, which requires a writable extraction location (configurable with `DOTNET_BUNDLE_EXTRACT_BASE_DIR`). Debug symbols from referenced projects may also appear in the publish directory and are not required to run the executable.

## Structure and tests

See [CONTRIBUTING.md](CONTRIBUTING.md) for command conventions, boundaries, and the test strategy.
