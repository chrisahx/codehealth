using CodeHealth.Analyzer.Languages.CSharp;

namespace CodeHealth.Analyzer.Metrics.Duplication;

/// <summary>Compares managed snapshots from ICodeAnalyzer without retaining native trees or source text.</summary>
public sealed class DuplicationAnalyzer
{
    private readonly int minimumTokens;
    private readonly int minimumLines;
    private readonly int maximumComparisons;
    private readonly int maximumMatchingWork;

    public DuplicationAnalyzer() : this(new DuplicationOptions()) { }

    public DuplicationAnalyzer(DuplicationOptions options)
    {
        if (options is null)
            throw new ArgumentNullException(nameof(options));
        if (options.MinimumTokens < 1 || options.MinimumCodeLines < 1
            || options.MaximumCandidateComparisons < 1 || options.MaximumMatchingWork < 1)
            throw new ArgumentOutOfRangeException(nameof(options));
        minimumTokens = options.MinimumTokens;
        minimumLines = options.MinimumCodeLines;
        maximumComparisons = options.MaximumCandidateComparisons;
        maximumMatchingWork = options.MaximumMatchingWork;
    }

    /// <summary>Source identities must be unique; callers normalize filesystem paths before comparison.</summary>
    public DuplicationReport Compare(IEnumerable<DuplicationInput> inputs, CancellationToken cancellationToken = default)
    {
        if (inputs is null)
            throw new ArgumentNullException(nameof(inputs));
        cancellationToken.ThrowIfCancellationRequested();
        var sources = inputs.OrderByDescending(i => i.IsTarget).ThenBy(i => i.Source, StringComparer.Ordinal).ToArray();
        if (sources.Any(s => string.IsNullOrEmpty(s.Source) || s.Analysis is null)
            || sources.Select(s => s.Source).Distinct(StringComparer.Ordinal).Count() != sources.Length)
            throw new ArgumentException("Provide unique, non-empty source identities and analysis snapshots.", nameof(inputs));

        var symbols = new Dictionary<(string Kind, string Text), int>();
        var segments = new List<Segment>();
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var tokens in source.Analysis.DuplicationSnapshot?.Segments ?? Array.Empty<IReadOnlyList<DuplicationToken>>())
            {
                var ids = new int[tokens.Count];
                for (var index = 0; index < tokens.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var key = (tokens[index].Kind, tokens[index].Text);
                    if (!symbols.TryGetValue(key, out var id))
                        symbols.Add(key, id = symbols.Count + 1);
                    ids[index] = id;
                }
                segments.Add(new Segment(source, tokens, ids));
            }
        }

        var matchingBudget = new WorkBudget(maximumMatchingWork);
        var consolidationBudget = new WorkBudget(maximumMatchingWork);
        var matches = FindMatches(segments, matchingBudget, cancellationToken, out var limited);
        var groups = Consolidate(matches, segments, consolidationBudget, cancellationToken);
        var workLimited = matchingBudget.Exhausted || consolidationBudget.Exhausted;
        limited |= workLimited;
        var sourceAvailabilities = sources.Select(Availability).ToArray();
        var status = sourceAvailabilities.All(a => a.Status == "unsupported") && sources.Length > 0 ? "unsupported"
            : limited || sourceAvailabilities.Any(a => a.Status != "supported") ? "incomplete" : "supported";
        var explanation = workLimited ? "Matching work limit reached; reported matches and percentages cover only part of the input."
            : limited ? "Candidate comparison limit reached; reported matches and percentages cover only part of the input."
            : status == "incomplete" ? "Some sources have incomplete or unavailable duplication coverage."
            : status == "unsupported" ? "Duplication is not implemented for these sources." : null;
        var availability = CSharpDuplicationExtractor.Availability(status, explanation);
        var summaries = new List<DuplicationSummary>();
        foreach (var source in sources.Where(s => s.IsTarget))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var local = Availability(source);
            // Reference damage or a search budget also limits each target's comparison coverage.
            if (local.Status == "supported" && status == "incomplete")
                local = CSharpDuplicationExtractor.Availability("incomplete", explanation);
            var eligible = new HashSet<int>();
            foreach (var segment in segments.Where(s => s.Source == source))
                AddRows(eligible, segment.Tokens, cancellationToken);
            var duplicated = new HashSet<int>();
            var sourceGroups = groups.Where(g => g.Occurrences.Any(o => o.Source == source.Source)).ToArray();
            foreach (var group in sourceGroups)
            {
                foreach (var occurrence in group.Occurrences.Where(o => o.Source == source.Source))
                {
                    // Intersect the occurrence range with actual eligible token rows, excluding blank/comment-only rows.
                    var last = occurrence.End.Column == 0 ? occurrence.End.Row - 1 : occurrence.End.Row;
                    foreach (var row in eligible)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (row >= occurrence.Start.Row && row <= last)
                            duplicated.Add(row);
                    }
                }
            }
            var hasSnapshot = source.Analysis.DuplicationSnapshot is not null;
            summaries.Add(new DuplicationSummary(source.Source, local,
                hasSnapshot ? eligible.Count : null, hasSnapshot ? duplicated.Count : null, sourceGroups.Length));
        }
        return new DuplicationReport(availability, groups, summaries.AsReadOnly());
    }

    private List<Match> FindMatches(List<Segment> segments, WorkBudget budget, CancellationToken token, out bool limited)
    {
        var index = new Dictionary<ulong, List<Window>>();
        var matches = new Dictionary<string, Match>(StringComparer.Ordinal);
        long comparisons = 0;
        limited = false;
        const ulong factor = 16777619;
        ulong power = 1;
        unchecked
        {
            for (var i = 1; i < minimumTokens; i++)
            {
                token.ThrowIfCancellationRequested();
                power *= factor;
            }
            for (var segmentIndex = 0; segmentIndex < segments.Count; segmentIndex++)
            {
                var segment = segments[segmentIndex];
                ulong hash = 0;
                for (var i = 0; i < segment.Ids.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    if (i >= minimumTokens)
                        hash -= (ulong)segment.Ids[i - minimumTokens] * power;
                    hash = hash * factor + (ulong)segment.Ids[i];
                    if (i + 1 < minimumTokens)
                        continue;
                    var start = i + 1 - minimumTokens;
                    if (!index.TryGetValue(hash, out var candidates))
                        index.Add(hash, candidates = new List<Window>());
                    foreach (var candidate in candidates)
                    {
                        token.ThrowIfCancellationRequested();
                        var other = segments[candidate.Segment];
                        if (!segment.Source.IsTarget && !other.Source.IsTarget)
                            continue;
                        if (++comparisons > maximumComparisons || !budget.TrySpend())
                        {
                            limited = true;
                            return matches.Values.ToList();
                        }
                        var distance = segmentIndex == candidate.Segment ? start - candidate.Start : int.MaxValue;
                        if (distance < minimumTokens)
                            continue;
                        // Across segments, an earlier maximal match contains this shifted window.
                        // Within a segment, the non-overlap distance cap can make a shifted
                        // match extend farther right or newly satisfy the line threshold.
                        if (segmentIndex != candidate.Segment && start > 0 && candidate.Start > 0
                            && segment.Ids[start - 1] == other.Ids[candidate.Start - 1])
                            continue;
                        var length = 0;
                        while (start + length < segment.Ids.Length && candidate.Start + length < other.Ids.Length
                            && length < distance)
                        {
                            token.ThrowIfCancellationRequested();
                            if (!budget.TrySpend())
                            {
                                limited = true;
                                return matches.Values.ToList();
                            }
                            if (segment.Ids[start + length] != other.Ids[candidate.Start + length])
                                break;
                            length++;
                        }
                        if (length < minimumTokens)
                            continue;
                        var firstRows = CountRows(segment, start, length, budget, token);
                        var secondRows = firstRows >= minimumLines ? CountRows(other, candidate.Start, length, budget, token) : 0;
                        if (budget.Exhausted)
                        {
                            limited = true;
                            return matches.Values.ToList();
                        }
                        if (firstRows < minimumLines || secondRows < minimumLines)
                            continue;
                        // Charge token traversal, key construction/hashing, and occurrence storage
                        // before allocating a potentially long sequence key.
                        if (!budget.TrySpend(4L * length + 2))
                        {
                            limited = true;
                            return matches.Values.ToList();
                        }
                        var key = string.Join(",", segment.Ids.Skip(start).Take(length));
                        if (!matches.TryGetValue(key, out var match))
                            matches.Add(key, match = new Match(length));
                        match.Windows.Add((segmentIndex, start));
                        match.Windows.Add((candidate.Segment, candidate.Start));
                    }
                    // Targets are indexed first. Reference-only pairs are never candidates.
                    if (segment.Source.IsTarget)
                        candidates.Add(new Window(segmentIndex, start));
                }
            }
        }
        return matches.Values.ToList();
    }

    private static IReadOnlyList<DuplicateGroup> Consolidate(List<Match> matches, List<Segment> segments,
        WorkBudget budget, CancellationToken token)
    {
        var retained = new List<Match>();
        foreach (var match in matches.OrderByDescending(m => m.Length)
            .ThenBy(m => m.Windows.Min(w => w.Segment)).ThenBy(m => m.Windows.Min(w => w.Start)))
        {
            token.ThrowIfCancellationRequested();
            // Charge occurrence traversal before sorting/filtering this sequence's copies.
            if (!budget.TrySpend(match.Windows.Count))
                break;
            // Keep disjoint occurrences of this sequence in each segment.
            var windows = match.Windows.OrderBy(w => w.Segment).ThenBy(w => w.Start).ToArray();
            match.Windows.Clear();
            var lastSegment = -1;
            var lastEnd = -1;
            foreach (var window in windows)
            {
                token.ThrowIfCancellationRequested();
                if (window.Segment == lastSegment && window.Start < lastEnd)
                    continue;
                match.Windows.Add(window);
                lastSegment = window.Segment;
                lastEnd = window.Start + match.Length;
            }
            if (match.Windows.Count < 2 || !match.Windows.Any(w => segments[w.Segment].Source.IsTarget))
                continue;
            var contained = retained.Any(larger => IsContained(match, larger, budget, token));
            if (budget.Exhausted)
                break;
            if (!contained)
                retained.Add(match);
        }
        return retained.Select((match, index) => new DuplicateGroup($"duplication-{index + 1}", match.Length,
            match.Windows.OrderBy(w => w.Segment).ThenBy(w => w.Start).Select(w =>
            {
                var segment = segments[w.Segment];
                return new DuplicateOccurrence(segment.Source.Source, segment.Source.IsTarget,
                    new SourceRange(segment.Tokens[w.Start].Start, segment.Tokens[w.Start + match.Length - 1].End));
            }).ToArray())).ToArray();
    }

    private static MetricAvailability Availability(DuplicationInput source) =>
        source.Analysis.MetricAvailabilities.FirstOrDefault(a => a.Metric == "duplication")
        ?? CSharpDuplicationExtractor.Availability("unsupported", "This analyzer did not supply duplication tokens.");

    private static bool IsContained(Match match, Match larger, WorkBudget budget, CancellationToken token)
    {
        foreach (var window in match.Windows)
        {
            var contained = false;
            foreach (var outer in larger.Windows)
            {
                token.ThrowIfCancellationRequested();
                if (!budget.TrySpend())
                    return false;
                if (outer.Segment == window.Segment && outer.Start <= window.Start
                    && outer.Start + larger.Length >= window.Start + match.Length)
                {
                    contained = true;
                    break;
                }
            }
            if (!contained)
                return false;
        }
        return true;
    }

    private static int CountRows(Segment segment, int start, int length, WorkBudget budget, CancellationToken token)
    {
        var rows = new HashSet<int>();
        for (var index = start; index < start + length; index++)
        {
            token.ThrowIfCancellationRequested();
            if (!budget.TrySpend())
                return 0;
            foreach (var row in segment.Tokens[index].Rows())
            {
                token.ThrowIfCancellationRequested();
                if (!budget.TrySpend())
                    return 0;
                rows.Add(row);
            }
        }
        return rows.Count;
    }

    private static void AddRows(HashSet<int> rows, IEnumerable<DuplicationToken> tokens, CancellationToken cancellationToken)
    {
        foreach (var token in tokens)
            foreach (var row in token.Rows())
            {
                cancellationToken.ThrowIfCancellationRequested();
                rows.Add(row);
            }
    }

    private sealed class WorkBudget(long remaining)
    {
        internal bool Exhausted { get; private set; }

        internal bool TrySpend(long amount = 1)
        {
            if (Exhausted || amount > remaining)
            {
                Exhausted = true;
                return false;
            }
            remaining -= amount;
            return true;
        }
    }

    private sealed class Segment(DuplicationInput source, IReadOnlyList<DuplicationToken> tokens, int[] ids)
    {
        internal DuplicationInput Source { get; } = source;
        internal IReadOnlyList<DuplicationToken> Tokens { get; } = tokens;
        internal int[] Ids { get; } = ids;
    }

    private sealed class Window(int segment, int start)
    {
        internal int Segment { get; } = segment;
        internal int Start { get; } = start;
    }

    private sealed class Match(int length)
    {
        internal int Length { get; } = length;
        internal HashSet<(int Segment, int Start)> Windows { get; } = new();
    }
}
