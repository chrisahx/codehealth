# C# duplication

Policy: **`csharp-token-duplication-v1`**. This is syntax-based exact-token clone
analysis, not semantic equivalence, compiler analysis, or a correctness rule.

## CLI scopes

Duplication runs automatically as part of `analyze`. Without a comparison path,
only explicitly supplied inputs participate: within a function, between functions,
and across supplied files. Redirected source text is one target source.
There is no implicit repository scan or comparison with previous runs.

```sh
codehealth analyze Foo.cs Bar.cs --language csharp --format json
codehealth analyze NewService.cs --compare-against ExistingService.cs --language csharp
codehealth analyze NewService.cs --compare-against ./src --language csharp --format json
```

`--compare-against <PATH>` accepts one file or directory. It currently requires
`--language csharp`. Targets retain the existing argument/manifest/stdin input
rules. References supply comparison evidence, not additional normal analysis
results. Only groups involving at least one target are emitted; unrelated
reference-to-reference duplication is not reported. Target-to-target and
within-target checks still run when references are supplied.

An explicit reference file is parsed with the requested grammar regardless of
extension or generated filename. A directory is recursively scanned for `.cs`
(case-insensitive), excluding:

- Directories named `.git`, `bin`, or `obj` (case-insensitive).
- Filenames ending in `.g.cs`, `.g.i.cs`, `.generated.cs`, or `.designer.cs`.
- Discovered symbolic links/reparse points (files and directories).

A symbolic-link directory cannot be used as the reference root. The generated
filename rule is not generated-content detection. `.gitignore` is **not** read;
other ignored/vendor directories are included. Choose a narrower comparison
path if needed. An empty directory is valid and adds no references.

Paths resolve against the working directory. Repeated normalized absolute paths
are read/parsed once, using case-insensitive identity on Windows and ordinal
identity elsewhere; targets take precedence over references. Hard-link and
explicit symbolic-link aliases are not collapsed by this path-based identity.
Target labels preserve their supplied spelling; discovered reference labels are
absolute paths. Positions use zero-based rows, UTF-16 columns, exclusive ends.

Missing/unreadable references or enumeration failures fail the invocation using
`input.file_not_found` or `input.read_failed` (exit 3), without a partial success
document. Cancellation remains exit 130. Findings are successful results on
stdout (exit 0), not execution errors.

To analyze the whole codebase rather than evaluate selected targets against it,
supply all relevant files as targets, for example:

```sh
rg --files -g '*.cs' -g '!**/bin/**' -g '!**/obj/**' |
  codehealth analyze --files-from - --language csharp --format json
```

## Eligible regions and tokens

The executable-function scope follows existing C# discovery: implemented methods,
constructors, destructors, operators, accessors, expression-bodied properties and
indexers, local functions, lambdas, anonymous methods, and top-level statements.
Declaration-only members and primary constructors have no eligible body.

- Compare contiguous tokens inside executable bodies, not signatures, attributes,
  constructor initializers, outer function braces, or expression-body arrows.
- Ignore comment nodes and formatting outside literals.
- Preserve token kind and exact text, including identifiers, literals, punctuation,
  and operators. Renamed variables, changed literals, and modified copies are not
  normalized into equivalence.
- Preserve complete string/character literals. Interpolated string expressions
  are conservatively atomic: even formatting/comments inside an interpolation
  expression affect equality.
- Keep nested block braces. They participate in matching and line counts.
- Extract nested functions independently, breaking the surrounding token sequence
  at the nested function rather than joining code across it.
- Never match across segment/function/source boundaries. Consecutive top-level
  statements form a region, broken by other declarations or damaged statements.

Each occurrence must contain **at least 50 tokens** and span **at least 5 eligible
code-bearing lines**. Both conditions are inclusive. Small demonstration snippets
may therefore produce no finding even when they are identical.

A code-bearing line is occupied by an eligible token; blank and comment-only
lines are excluded. All rows occupied by an atomic multiline literal count,
including blank-looking literal content. These line-based thresholds are
formatting-sensitive even though token equality ignores external formatting.

## Matching and aggregation

A shared language-independent engine indexes token windows, verifies hash
candidates with token equality, and extends exact matches. Hash equality alone
is never evidence of duplication. The engine does not compare different language
policies.

A duplicate group contains a matching sequence and at least two distinct,
non-overlapping occurrences. Within one segment, an occurrence cannot overlap
itself; repeated copies are selected in source order. Shifted same-segment
matches are evaluated independently: the non-overlap length cap can let a shifted
match cover additional tokens or satisfy the line threshold even when an earlier
match did not. Groups whose occurrences
are all contained in an already retained larger group are suppressed. Partially
shared sequences may still form separate groups, so groups are review evidence,
not a unique decomposition of a program.

`duplicatedLines` counts the union of eligible target rows participating in
reported groups, once per row even when different groups overlap. Both the first
occurrence and its copies count as duplicated. Reference-only rows never inflate
the target denominator.

```text
percentage = 100 * duplicatedLines / eligibleLines
```

The percentage is unavailable when there are no eligible lines. Unsupported
languages and analyzers without token snapshots have unavailable line counts,
not guessed zeros.

Damaged functions/top-level statements are excluded. Unaffected discovered bodies
can still contribute, including valid nested functions. Syntax recovery makes
coverage `incomplete`; it may conceal function boundaries. Damaged references
also make target comparison coverage incomplete.

To bound pathological repetitive inputs, defaults limit candidate comparisons to
1,000,000 and matching work to 1,000,000 units **per phase** (candidate matching
and group consolidation each receive a separate allowance). Matching work charges
candidate visits, individual token comparisons during extension, token/row visits
during line checks, and a length-based allowance before sequence-key allocation.
Consolidation charges occurrence traversal and individual containment comparisons.
This bounds repeated full-match work that a candidate-count limit alone cannot.
The work allowance is deterministic, not a wall-clock timeout; parsing and linear
input extraction are not limited by it.

Hitting either limit retains only verified, consolidated groups and marks coverage
incomplete with an explanation identifying the limit. Consolidation may itself
stop early, so not every discovered candidate is necessarily reported. Percentages
then describe only reported matches, not a complete duplication measurement. No persistent index or cache is
used. Memory scales with retained analysis results and extracted tokens; native
parsing cannot be interrupted, but traversal/matching check cancellation.

## Result contract

Analysis JSON remains schema version **2**, with additive fields:

- Each target's `analysis.metricAvailabilities` includes `duplication` token
  extraction availability, alongside the existing three metrics.
- Top-level `duplication.availability` describes the complete comparison run.
- `duplication.targets` contains target-only source summaries: `availability`,
  `eligibleLines`, `duplicatedLines`, `duplicateGroupCount`, and `percentage`.
- Each affected target function's `findings` contains a
  `maintainability.duplication` warning per occurrence, with `metric: duplication`,
  token-count `value`, the occurrence `location`, conditional `suggestions`, and
  `groupId` linking to `duplication.groups[].id`.
- Findings attach only to the innermost containing function, not its enclosing
  functions. Top-level code uses its existing top-level function result. An
  occurrence without a containing function falls back to `analysis.findings`.
  Reference-only occurrences never receive findings.
- `duplication.groups` contains deterministic run-local IDs, `tokenCount`,
  `ruleCode: maintainability.duplication`, `severity: warning`, `suggestion`, and
  `occurrences` with `source`, `isTarget`, `start`, and `end`.

Unavailable nullable values are omitted in CLI JSON. Group IDs are stable for
identical inputs and options, not persistent identities across edits.
Per-source extraction availability does not guarantee complete cross-source
comparison: inspect the report/summary availability as well. Internal tokens
are not serialized. Existing function metrics and other metric findings are
preserved. `groupId` is optional and omitted on findings without a group link.

Text output renders duplication warnings alongside other function/source findings.
The run-level section retains coverage, target summaries, and duplicate-group
locations (distinguishing targets and references) as shared evidence, without
repeating those warnings. Identical syntax
does not prove shared responsibility or that extraction is safe.

## Library API

The existing single-source API remains usable. `TreeSitterCodeAnalyzer.Analyze`
extracts a managed duplication snapshot while the tree is alive. Compare those
results without retaining native resources or reparsing:

```csharp
using CodeHealth.Analyzer;
using CodeHealth.Analyzer.Metrics.Duplication;

ICodeAnalyzer analyzer = new TreeSitterCodeAnalyzer();
var target = analyzer.Analyze(targetText, AnalysisLanguage.CSharp);
var reference = analyzer.Analyze(referenceText, AnalysisLanguage.CSharp);
var matcher = new DuplicationAnalyzer();
var report = matcher.Compare(new[]
{
    new DuplicationInput("target.cs", target),
    new DuplicationInput("existing.cs", reference, isTarget: false)
});
var targetWithFindings = DuplicationFindings.Apply("target.cs", target, report);
```

`Compare` returns shared evidence; `DuplicationFindings.Apply` projects it into
an enriched target analysis snapshot without mutating the original or references.
Applying again replaces duplication findings (rather than appending duplicates),
preserves unrelated findings, and removes stale duplication findings when the new
comparison has no matches. The CLI performs this projection automatically.

Callers supply unique non-empty source identities and handle I/O/path identity;
the analyzer library does not discover filesystem inputs. Custom `ICodeAnalyzer`
implementations that do not supply built-in token snapshots are reported as
unsupported for duplication.

`new DuplicationAnalyzer(new DuplicationOptions { MinimumTokens = 50,
MinimumCodeLines = 5, MaximumCandidateComparisons = 1_000_000,
MaximumMatchingWork = 1_000_000 })` configures the
matcher. All limits must be positive and are snapshotted at construction. CLI
threshold overrides are not provided. `AddCodeHealthAnalyzer()` also registers
the matcher, preserving existing service registrations. The library remains
.NET Standard 2.0 and independent of CLI/terminal types.
