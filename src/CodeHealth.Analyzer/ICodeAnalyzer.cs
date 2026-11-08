namespace CodeHealth.Analyzer;

/// <summary>Inspects source text using an explicitly selected language grammar.</summary>
public interface ICodeAnalyzer
{
    /// <summary>
    /// Parses source text, returning a syntax tree and error/missing nodes.
    /// Cancellation is checked before and after the synchronous native parse and during traversal;
    /// the native parse itself cannot be interrupted by this binding.
    /// </summary>
    AnalysisResult Analyze(
        string content,
        AnalysisLanguage language,
        CancellationToken cancellationToken = default);
}
