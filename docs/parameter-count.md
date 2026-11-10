# C# parameter count (policy `csharp-parameter-count-v1`)

This metric counts explicitly declared function parameters, not call-site
arguments. It is syntax-based and currently supports C# only.

## Counting policy

- Each declared parameter counts once, including optional parameters, `params`,
  `ref`, `out`, `in`, and an extension method's explicitly declared `this` parameter.
- Tuple and object parameters count as one each, regardless of their members.
- Generic type parameters, attributes, default-value expressions, and implicit
  receivers do not add to the count.
- Methods, constructors, destructors, operators, local functions, lambdas, and
  anonymous methods reuse the existing executable-function discovery scope.
  Nested functions are measured independently; call-site arguments do not count.
- Both single-parameter and parenthesized lambda signatures are measured.
- An anonymous method with an explicit empty list (`delegate() {}`) has count 0.
  An omitted list (`delegate {}`) requires semantic context to know its callable
  signature: omit `parameterCount`, never report a misleading zero. The analyzer
  library and CLI text report per-function availability as `unsupported` with an
  explanation; CLI JSON only contains the file-level availability list.
- Accessors (including expression-bodied properties/indexers) have zero explicitly
  declared function parameters. Implicit `value` parameters do not count. Indexer
  parameters belong to the indexer declaration, not its accessor units, and are
  outside this increment's coverage.
- The synthetic `<top-level>` function has zero declared parameters; implicit
  command-line arguments do not count.
- Declaration-only members, automatic accessors, and primary constructors are
  outside the executable-function discovery scope. They are not added by this
  metric. Complexity coverage remains unchanged.

Examples: `void M()` -> 0; `void M(int a, int b, int c)` -> 3;
`void M((int x, int y) point, params int[] values)` -> 2;
`(a, b) => a + b` -> 2.

## Threshold and guidance

The default target is **3**, with a warning only when the count is **greater than
3**. Three parameters produce a measurement but **no finding**. This is a
pragmatic Clean Code-inspired guideline: zero to two parameters are generally
preferred, three are accepted, and four or more warrant review. It is not a
correctness rule or a requirement to refactor every API.

Configure `AnalyzerOptions.ParameterCountTarget` with a nonnegative integer
(including zero). The analyzer validates and snapshots configuration at
construction, including when resolved through DI. There is no CLI threshold
option in this increment.

Above the target, finding `design.parameter-count` has severity `warning`, metric
`parameterCount`, numeric value/target, the function range, and deterministic
suggestions. Guidance recommends reviewing responsibilities, cohesive parameter
objects, and potentially derived inputs. Constructors additionally receive
class/dependency-responsibility guidance. These are conditional review prompts,
not claims of semantic safety. Do not replace explicit inputs with mutable shared
state or unrelated options bags just to lower the measurement.

## Results and compatibility

`analysis.functions[].metrics.parameterCount` is an integer alongside
`cyclomaticComplexity`. Both metrics can produce findings on the same function.

CLI JSON has one `analysis.metricAvailabilities` list with `metric`, `policy`,
`status`, and optional `explanation`. It describes file-level availability, not a
guarantee of every measurement on every function. The singular availability and
per-function lists are omitted from CLI JSON. The analyzer library retains both
for consumers and text rendering, including omitted-anonymous-list explanations.
Existing function `status`/`explanation` semantics remain tied to conservative
syntax recovery, not to whether every metric is supported.

Other languages report `unsupported`, not zero. Supported C# with no executable
functions has `functions: []`. Syntax recovery makes file availability
`incomplete`, since boundaries may have been lost. Recognized damaged functions
have empty metrics and no metric findings; unaffected functions remain
measurable. A healthy signature inside a damaged function is not counted in this
initial conservative policy.

Text includes both metric availability summaries and per-function measurements,
findings and suggestions. Findings stay on stdout and return exit **0**.
Analysis JSON uses `schemaVersion: 2`, removing version 1's singular and
per-function availability fields; errors retain version 1. Consumers must ignore
unknown additive fields.
Positions retain zero-based rows, UTF-16 columns and exclusive ends. No source
input, syntax tree, or complexity counting rules change.
