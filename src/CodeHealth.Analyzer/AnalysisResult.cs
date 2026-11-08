namespace CodeHealth.Analyzer;

/// <summary>A managed snapshot, independent of native parser resource lifetimes.</summary>
public sealed class AnalysisResult(string syntaxTree,
    bool hasErrors, IReadOnlyList<SyntaxDiagnostic> diagnostics)
{
    public string SyntaxTree { get; } = syntaxTree;
    public bool HasErrors { get; } = hasErrors;
    public IReadOnlyList<SyntaxDiagnostic> Diagnostics { get; } = diagnostics;
}

/// <summary>A Tree-sitter ERROR or missing node; not a compiler diagnostic.</summary>
public sealed class SyntaxDiagnostic(string nodeType, bool isMissing, SourcePosition start, SourcePosition end)
{
    public string NodeType { get; } = nodeType;
    public bool IsMissing { get; } = isMissing;
    public SourcePosition Start { get; } = start;
    public SourcePosition End { get; } = end;
}

/// <summary>A zero-based row and UTF-16 code-unit column; end positions are exclusive.</summary>
public sealed class SourcePosition(int row, int column)
{
    public int Row { get; } = row;
    public int Column { get; } = column;
}
