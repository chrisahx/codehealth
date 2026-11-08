namespace CodeHealth.Analyzer.Metrics.CyclomaticComplexity;

internal static class CyclomaticComplexityCalculator
{
    internal static int Calculate(IEnumerable<DecisionEvidence> decisions, CancellationToken cancellationToken)
    {
        var value = 1;
        foreach (var decision in decisions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            value++;
        }
        return value;
    }
}
