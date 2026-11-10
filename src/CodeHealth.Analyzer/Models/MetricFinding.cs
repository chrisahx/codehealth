namespace CodeHealth.Analyzer;

/// <summary>A reusable finding contract; numeric threshold details are optional.</summary>
public sealed class MetricFinding(string ruleCode, string severity, string message,
    SourceRange location, IReadOnlyList<RefactoringSuggestion> suggestions,
    string? metric = null, int? value = null, int? target = null, string? groupId = null)
{
    public string RuleCode { get; } = ruleCode;
    public string Severity { get; } = severity;
    public string Message { get; } = message;
    public SourceRange Location { get; } = location;
    public IReadOnlyList<RefactoringSuggestion> Suggestions { get; } = suggestions;
    public string? Metric { get; } = metric;
    public int? Value { get; } = value;
    public int? Target { get; } = target;
    public string? GroupId { get; } = groupId;
}

/// <summary>Shared by findings from any metric, without native or rendering dependencies.</summary>
public sealed class RefactoringSuggestion(string code, string message, SourceRange? location = null)
{
    public string Code { get; } = code;
    public string Message { get; } = message;
    public SourceRange? Location { get; } = location;
}
