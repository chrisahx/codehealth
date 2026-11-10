using System.Collections.ObjectModel;
using CodeHealth.Analyzer.Metrics.CyclomaticComplexity;
using CodeHealth.Analyzer.Metrics.FunctionLineCount;
using CodeHealth.Analyzer.Metrics.ParameterCount;
using TreeSitter;

namespace CodeHealth.Analyzer.Languages.CSharp;

internal static class CSharpFunctionDiscovery
{
    internal static bool IsFunction(Node node) => node.Type is
        "method_declaration" or "constructor_declaration" or "destructor_declaration" or
        "operator_declaration" or "conversion_operator_declaration" or "local_function_statement" or
        "lambda_expression" or "anonymous_method_expression" or "accessor_declaration"
        || IsExpressionProperty(node);

    private static bool IsExpressionProperty(Node node) =>
        node.Type is "property_declaration" or "indexer_declaration"
        && node.NamedChildren.Any(c => c.Type == "arrow_expression_clause");

    internal static IReadOnlyList<FunctionAnalysis> Analyze(Node root, int target, int parameterTarget, int lineTarget, CancellationToken token)
    {
        var functions = new List<FunctionAnalysis>();
        var globals = root.NamedChildren.Where(c => c.Type == "global_statement"
            && !c.NamedChildren.Any(IsFunction)).ToArray();
        if (globals.Length > 0)
        {
            var range = new SourceRange(CSharpCyclomaticComplexityRules.Range(globals[0]).Start,
                CSharpCyclomaticComplexityRules.Range(globals[globals.Length - 1]).End);
            functions.Add(Measure("<top-level>", "top-level", range, globals,
                globals.Any(n => n.HasError), null, target, parameterTarget, lineTarget, token));
        }

        var pending = new Stack<(Node Node, string Scope)>();
        var fileNamespace = root.NamedChildren.FirstOrDefault(c => c.Type == "file_scoped_namespace_declaration")
            ?.GetChildForField("name")?.Text ?? "";
        pending.Push((root, fileNamespace));
        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var (node, scope) = pending.Pop();
            var childScope = scope;
            if (IsFunction(node))
            {
                var name = Qualify(scope, Name(node));
                var bodies = node.NamedChildren.Where(c => c.Type is "block" or "arrow_expression_clause"
                    or "constructor_initializer").ToArray();
                // Lambda bodies may be arbitrary expressions, not just blocks.
                if (node.Type is "lambda_expression" or "anonymous_method_expression")
                {
                    var body = node.GetChildForField("body");
                    if (body is not null)
                        bodies = new[] { body };
                }
                if (bodies.Length > 0)
                    functions.Add(Measure(name, Kind(node), CSharpCyclomaticComplexityRules.Range(node),
                        bodies, node.HasError, node, target, parameterTarget, lineTarget, token));
                childScope = name;
            }
            else if (node.Type is "class_declaration" or "struct_declaration" or "record_declaration"
                or "interface_declaration" or "namespace_declaration" or "file_scoped_namespace_declaration"
                or "property_declaration" or "indexer_declaration" or "event_declaration")
            {
                childScope = Qualify(scope, node.GetChildForField("name")?.Text ?? "this");
            }
            foreach (var child in node.NamedChildren.Reverse())
                pending.Push((child, childScope));
        }
        return functions.AsReadOnly();
    }

    private static FunctionAnalysis Measure(string name, string kind, SourceRange range,
        IEnumerable<Node> bodies, bool damaged, Node? function, int target, int parameterTarget, int lineTarget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (damaged)
            return new FunctionAnalysis(name, kind, range,
                new ReadOnlyDictionary<string, int>(new Dictionary<string, int>()),
                Array.Empty<DecisionEvidence>(), Array.Empty<MetricFinding>(),
                "Syntax errors in this function make measurement unreliable.",
                Array.AsReadOnly(new[]
                {
                    new MetricAvailability("incomplete", "Syntax errors in this function make measurement unreliable."),
                    CSharpParameterCountRules.Availability("incomplete", "Syntax errors in this function make measurement unreliable."),
                    CSharpFunctionLineCountRules.Availability("incomplete", "Syntax errors in this function make measurement unreliable.")
                }));
        var nodes = CSharpCyclomaticComplexityRules.Walk(bodies, token).ToArray();
        var decisions = CSharpCyclomaticComplexityRules.Decisions(nodes, token);
        var value = CyclomaticComplexityCalculator.Calculate(decisions, token);
        var patterns = value > target ? CSharpRefactoringPatterns.Suggest(nodes, token)
            : Array.Empty<RefactoringSuggestion>();
        var metrics = new Dictionary<string, int> { ["cyclomaticComplexity"] = value };
        var findings = CyclomaticComplexityGuidance.Create(value, target, range, patterns).ToList();
        var parameterCount = CSharpParameterCountRules.Count(function, token);
        var parameterAvailability = parameterCount.HasValue
            ? CSharpParameterCountRules.Availability("supported")
            : CSharpParameterCountRules.Availability("unsupported",
                "This anonymous method omits its parameter list; its parameter count requires semantic information.");
        if (parameterCount.HasValue)
        {
            metrics.Add("parameterCount", parameterCount.Value);
            findings.AddRange(ParameterCountGuidance.Create(parameterCount.Value, parameterTarget, range, kind));
        }
        var lineCount = CSharpFunctionLineCountRules.Count(bodies, token);
        metrics.Add("functionLineCount", lineCount);
        findings.AddRange(FunctionLineCountGuidance.Create(lineCount, lineTarget, range));
        return new FunctionAnalysis(name, kind, range,
            new ReadOnlyDictionary<string, int>(metrics), decisions, findings.AsReadOnly(),
            metricAvailabilities: Array.AsReadOnly(new[]
            {
                new MetricAvailability("supported"), parameterAvailability,
                CSharpFunctionLineCountRules.Availability("supported")
            }));
    }

    private static string Qualify(string scope, string name) => scope.Length == 0 ? name : scope + "." + name;

    private static string Name(Node node) => node.Type switch
    {
        "lambda_expression" => $"<lambda@{node.StartPosition.Row}:{node.StartPosition.Column}>",
        "anonymous_method_expression" => $"<anonymous@{node.StartPosition.Row}:{node.StartPosition.Column}>",
        "accessor_declaration" => node.GetChildForField("name")?.Text
            ?? node.Children.First().Text,
        "property_declaration" or "indexer_declaration" => (node.GetChildForField("name")?.Text ?? "this") + ".get",
        "operator_declaration" => "operator " + node.GetChildForField("operator")?.Text,
        "conversion_operator_declaration" => "operator " + node.GetChildForField("type")?.Text,
        _ => node.GetChildForField("name")?.Text ?? node.Type,
    };

    private static string Kind(Node node) => node.Type switch
    {
        "method_declaration" => "method",
        "constructor_declaration" => "constructor",
        "destructor_declaration" => "destructor",
        "local_function_statement" => "local-function",
        "lambda_expression" => "lambda",
        "anonymous_method_expression" => "anonymous-method",
        "accessor_declaration" or "property_declaration" or "indexer_declaration" => "accessor",
        _ => "operator",
    };
}
