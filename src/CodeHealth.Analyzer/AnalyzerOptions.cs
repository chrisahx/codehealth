namespace CodeHealth.Analyzer;

public sealed class AnalyzerOptions
{
    public int CyclomaticComplexityTarget { get; set; } = 5;
    public int ParameterCountTarget { get; set; } = 3;
    public int FunctionLineCountTarget { get; set; } = 30;
}
