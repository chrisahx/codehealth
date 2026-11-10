# C# syntax cyclomatic complexity (policy `csharp-syntax-v1`)

This is a syntax-based approximation, not compiler control-flow analysis or a claim
of compatibility with other tools. Only C# currently supports this metric.

An implemented function starts at 1. Add 1 for each `if`, `for`, `foreach`,
`while`, `do`, `catch`, conditional `?:`, short-circuit `&&`/`||`, switch guard
(`when`), and pattern `and`/`or`. Pattern `not` adds nothing. `else`, `try`,
`finally`, `??`, `??=`, conditional access, bitwise operators, and query clauses
add nothing. A catch filter's condition can contain counted expressions, but the
filter itself adds nothing beyond the catch. A do/while loop counts once.

For switch statements, count 1 per section containing a non-default case,
regardless of how many labels share its body. A default-only section adds 0.
For switch expressions, count 1 per non-discard arm; an unguarded `_` arm adds 0.
A guarded discard arm counts as an alternative as well as counting its guard.
Pattern combinators and guards add their own decisions even in shared sections.
For example `case 1: case 2: break; default: break;` adds 1;
`x switch { 1 or 2 => 3, _ => 4 }` adds 2 (arm plus `or`).

Measure methods, constructors (including initializer expressions), destructors,
operators, local functions, lambdas, anonymous methods, and implemented accessors.
Expression-bodied properties/indexers are getter units. Declaration-only members
and automatic accessors have no measurement. Top-level statements form one
`<top-level>` function. Initializers outside executable functions are not units,
but lambdas in them are. Nested function decisions belong only to the nested unit.

Names are qualified by containing namespaces/types/functions. Accessors use
`Property.get`/`set`/`init` (or `this.get` for indexers); expression getters use
`.get`. Anonymous units use `<lambda@row:column>` or `<anonymous@row:column>`.
Ranges distinguish overloads and use zero-based rows, UTF-16 columns, exclusive
ends, like syntax diagnostics. A function range covers its declaration; top-level
ranges span the first through last global statement.

Examples (function body -> complexity): `{}` -> 1; `if (a && b) F();` -> 3;
`try { F(); } catch { G(); } finally { H(); }` -> 2;
`return a ? b : c;` -> 2. Local functions/lambdas are separate measurements.

## Results and guidance

The `cyclomaticComplexity` entry in `analysis.metricAvailabilities` has `status`
(`supported`, `unsupported`, or `incomplete`), `metric: cyclomaticComplexity`,
`policy`, and an optional
`explanation`. Supported with `functions: []` means no executable units found.
Unsupported languages retain syntax inspection, not a zero complexity.
Any C# syntax error makes file availability incomplete: recovery can lose entire
function boundaries. Recognized damaged units have `status: incomplete`, an
explanation, empty metrics and no findings; unaffected units are still measured.
This is deliberately conservative, including errors inside nested functions.

CLI JSON has a single `analysis.metricAvailabilities` list for complexity,
[parameter count](parameter-count.md), and [body line count](function-line-count.md).
It has no singular availability or per-function availability lists. The analyzer
library retains its singular complexity availability and per-function details
for library consumers and text rendering; function `status` remains unchanged.

Functions have `name`, `kind`, `start`, `end`, `status`, optional `explanation`,
`metrics`, `decisions` (kind and range), and `findings`. Measurements are separate
from findings. Above the default configurable analyzer target of 5, emit warning
`complexity.cyclomatic`, with `metric`, `value`, `target`, range and suggestions.
Findings use `ruleCode`; suggestions use `code`, `message`, and optional range.
Numeric fields are optional for reuse by nonnumeric rules.

Suggestions are deterministic and conservative. Simple equality-to-literal
return chains can suggest a lookup; exact repeated conditional bodies can suggest
consolidation. Neither transformation is asserted to be semantically safe.
Otherwise guidance recommends reviewing meaningful responsibilities and testing
paths, without claiming a score reduction. Guard clauses and named predicates
may improve readability without lowering complexity; switching syntax alone
does not guarantee improvement. Warnings remain successful results (exit 0).

Analysis JSON uses schema version 2, which removes version 1's singular and
per-function availability fields. Error JSON remains version 1. Consumers must
tolerate unknown additive fields; removing/changing the meaning or type of
existing contract fields requires a schema version change.
