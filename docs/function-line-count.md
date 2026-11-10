# C# function body line count (policy `csharp-function-line-count-v1`)

This metric measures physical lines containing code in an executable function's
body. It is syntax-based, supports C# only, and is formatting-sensitive. It is
not a statement count, complexity measurement, or correctness rule.

## Counting policy

- Count each occupied physical row once, even when it contains multiple statements.
- Exclude the function's signature, attributes, constructor initializer
  (`: base(...)` / `: this(...)`), and outer body braces.
- Exclude blank lines and comment-only lines. A line with code and a trailing or
  leading comment still counts once. Comments are identified through syntax,
  not text matching, so comment-like text inside strings remains code.
- Include control-flow lines and nested block braces, even brace-only lines.
- Include all occupied rows of multiline expressions and string literals,
  including blank content lines within literals. Literal content is not a comment.
- Empty or comment-only bodies count as **0**. A one-line expression body counts
  as **1**. Expression-bodied members measure the expression, excluding the
  declaration's `=>` and terminating semicolon.
- Nested local functions, lambdas, and anonymous methods contribute all their
  code lines (including their declarations and braces) to the enclosing body's
  size. Their own bodies are also measured separately. This intentionally differs
  from cyclomatic complexity, which excludes nested-function decisions.
- Reuse existing executable-function discovery: methods, constructors,
  destructors, operators, local functions, lambdas, anonymous methods, accessors,
  and expression-bodied properties/indexers. Declaration-only members, automatic
  accessors, and primary constructors are not added by this metric.
- The synthetic `<top-level>` unit measures its executable global statements.
  Standalone top-level local-function declarations are separate units, not part
  of this synthetic body. Lambdas within global statements contribute their lines.
- Use syntax-token row ranges, with exclusive ends: a token ending at column zero
  does not occupy that ending row. LF and CRLF produce the same measurement.

Example:

```csharp
public int Calculate(int value) // excluded signature
{                              // excluded outer brace
    // Explain the calculation // excluded comment
    var adjusted = value + 1;  // counted row 1

    return adjusted * 2;       // counted row 2
}                              // excluded outer brace
```

The function's `functionLineCount` is **2**.

## Threshold and guidance

The default target is **30**. Exactly 30 lines produces no finding; 31 or more
produces `maintainability.function-line-count`, severity `warning`, with metric
`functionLineCount`, measured value, target, function range, and deterministic
refactoring guidance.

Guidance recommends reviewing responsibilities and considering extraction of
cohesive operations with meaningful names, testing affected behavior. It does
not guarantee semantic safety or recommend compressing formatting to lower the
measurement. Thirty is a pragmatic review threshold, not a universal limit.

Configure `AnalyzerOptions.FunctionLineCountTarget` with a nonnegative integer.
Construction validates and snapshots this target alongside the existing targets,
including through DI. There is no CLI threshold override.

## Results and recovery

`analysis.functions[].metrics.functionLineCount` is an integer alongside
`cyclomaticComplexity` and `parameterCount`. All three metrics may produce
findings independently on the same function.

The CLI's single `analysis.metricAvailabilities` list contains an entry with
metric `functionLineCount` and policy `csharp-function-line-count-v1`. There are
no singular or per-function availability fields in CLI JSON. The analyzer library
retains detailed availability for consumers and text rendering. Other languages
report `unsupported`, never a guessed zero. Supported C# with no executable
functions has an empty function list.

Syntax recovery makes analysis-level availability `incomplete`. Recognized
damaged functions have empty metrics and no findings; unaffected functions can
still be measured. Nested syntax damage also makes the enclosing function
incomplete, following existing conservative recovery behavior.

Existing function status/explanation semantics and metric meanings remain
unchanged. Analysis JSON uses `schemaVersion: 2`, removing version 1's singular
and per-function availability fields; errors retain version 1. Consumers must
ignore unknown additive fields.
Locations remain zero-based rows and UTF-16 columns with exclusive ends.

Text output displays availability, measurements, warnings, and suggestions.
Warnings remain successful results on stdout, with exit **0** and no stderr
execution error. Input handling and `AnalyzeCommand` orchestration are unchanged.
