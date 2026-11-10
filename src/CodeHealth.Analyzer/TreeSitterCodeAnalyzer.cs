using System.Runtime.InteropServices;
using CodeHealth.Analyzer.Languages.CSharp;
using TreeSitter;

namespace CodeHealth.Analyzer;

/// <summary>A stateless analyzer owning a fresh native parser for each invocation.</summary>
public sealed class TreeSitterCodeAnalyzer : ICodeAnalyzer
{
    private readonly int complexityTarget;
    private readonly int parameterCountTarget;
    private readonly int functionLineCountTarget;

    public TreeSitterCodeAnalyzer() : this(new AnalyzerOptions()) { }

    public TreeSitterCodeAnalyzer(AnalyzerOptions options)
    {
        if (options is null)
            throw new ArgumentNullException(nameof(options));
        if (options.CyclomaticComplexityTarget < 1)
            throw new ArgumentOutOfRangeException(nameof(options));
        if (options.ParameterCountTarget < 0)
            throw new ArgumentOutOfRangeException(nameof(options));
        if (options.FunctionLineCountTarget < 0)
            throw new ArgumentOutOfRangeException(nameof(options));
        complexityTarget = options.CyclomaticComplexityTarget;
        parameterCountTarget = options.ParameterCountTarget;
        functionLineCountTarget = options.FunctionLineCountTarget;
    }

    public AnalysisResult Analyze(string content, AnalysisLanguage language,
        CancellationToken cancellationToken = default)
    {
        if (content is null)
            throw new ArgumentNullException(nameof(content));
        if (!Enum.IsDefined(typeof(AnalysisLanguage), language))
            throw new ArgumentOutOfRangeException(nameof(language));
        cancellationToken.ThrowIfCancellationRequested();

        var grammarId = language switch
        {
            AnalysisLanguage.CSharp => "c-sharp",
            AnalysisLanguage.EmbeddedTemplate => "embedded-template",
            AnalysisLanguage.OcamlType => "ocaml-type",
            _ => language.ToString().ToLowerInvariant(),
        };
        using var grammar = new Language(
            ResolveGrammarLibrary(grammarId), "tree_sitter_"
                + grammarId.Replace('-', '_'));
        using var parser = new Parser(grammar);
        using var tree = parser.Parse(content)
            ?? throw new InvalidOperationException("Tree-sitter did not produce a syntax tree.");
        cancellationToken.ThrowIfCancellationRequested();

        var root = tree.RootNode;
        var diagnostics = new List<SyntaxDiagnostic>();
        var pending = new Stack<Node>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = pending.Pop();
            if (node.IsError || node.IsMissing)
                diagnostics.Add(new SyntaxDiagnostic(node.Type, node.IsMissing,
                    new SourcePosition(node.StartPosition.Row, node.StartPosition.Column),
                    new SourcePosition(node.EndPosition.Row, node.EndPosition.Column)));
            // Include anonymous children too: missing punctuation is often unnamed.
            foreach (var child in node.Children.Reverse())
                pending.Push(child);
        }

        var expression = root.Expression;
        cancellationToken.ThrowIfCancellationRequested();
        var availability = language != AnalysisLanguage.CSharp
            ? new MetricAvailability("unsupported", "Cyclomatic complexity is not implemented for this language.")
            : root.HasError
                ? new MetricAvailability("incomplete", "Syntax recovery may hide function boundaries; damaged functions are not measured.")
                : new MetricAvailability("supported");
        var parameterAvailability = CSharpParameterCountRules.Availability(availability.Status,
            language != AnalysisLanguage.CSharp
                ? "Parameter count is not implemented for this language."
                : availability.Explanation);
        var lineAvailability = CSharpFunctionLineCountRules.Availability(availability.Status,
            language != AnalysisLanguage.CSharp
                ? "Function line count is not implemented for this language."
                : availability.Explanation);
        var functions = language == AnalysisLanguage.CSharp
            ? CSharpFunctionDiscovery.Analyze(root, complexityTarget, parameterCountTarget, functionLineCountTarget, cancellationToken)
            : Array.Empty<FunctionAnalysis>();
        cancellationToken.ThrowIfCancellationRequested();
        var duplicationAvailability = CSharpDuplicationExtractor.Availability(availability.Status,
            language != AnalysisLanguage.CSharp
                ? "Duplication is not implemented for this language."
                : availability.Explanation);
        var snapshot = language == AnalysisLanguage.CSharp
            ? CSharpDuplicationExtractor.Extract(root, cancellationToken) : null;
        return new AnalysisResult(expression, root.HasError, diagnostics.AsReadOnly(), availability, functions,
            Array.AsReadOnly(new[] { availability, parameterAvailability, lineAvailability, duplicationAvailability }))
        {
            DuplicationSnapshot = snapshot
        };
    }

    private static string ResolveGrammarLibrary(string grammarId)
    {
        var library = "tree-sitter-" + grammarId;
        // The binding's custom loader does not search .NET's single-file extraction
        // directory. Use the host-provided native search paths, then its normal loader.
        var fileName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? library + ".dll"
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "lib" + library + ".dylib"
            : "lib" + library + ".so";
        if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string directories)
        {
            foreach (var directory in directories.Split(Path.PathSeparator))
            {
                if (string.IsNullOrEmpty(directory))
                    continue;
                var path = Path.Combine(directory, fileName);
                if (File.Exists(path))
                    return path;
            }
        }
        return library;
    }
}
