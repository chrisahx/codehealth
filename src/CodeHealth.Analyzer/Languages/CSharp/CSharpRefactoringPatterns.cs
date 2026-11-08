using TreeSitter;

namespace CodeHealth.Analyzer.Languages.CSharp;

internal static class CSharpRefactoringPatterns
{
    internal static IReadOnlyList<RefactoringSuggestion> Suggest(IReadOnlyList<Node> nodes, CancellationToken token)
    {
        var suggestions = new List<RefactoringSuggestion>();
        var mappings = new Dictionary<string, List<Node>>();
        var bodies = new Dictionary<string, List<Node>>();
        foreach (var node in nodes)
        {
            token.ThrowIfCancellationRequested();
            if (node.Type != "if_statement")
                continue;
            var condition = node.GetChildForField("condition");
            var consequence = node.GetChildForField("consequence");
            if (condition is null || consequence is null)
                continue;
            // Exact syntax only: no claims about symbols, purity, or equivalence.
            if (consequence.Type != "empty_statement"
                && (consequence.Type != "block" || consequence.NamedChildren.Any()))
                Add(bodies, consequence.Text, node);
            if (condition.Type != "binary_expression" || !condition.Children.Any(c => c.Type == "=="))
                continue;
            var left = condition.GetChildForField("left");
            var right = condition.GetChildForField("right");
            var statement = consequence.Type == "block" && consequence.NamedChildren.Count() == 1
                ? consequence.NamedChildren.First() : consequence;
            if (left?.Type == "identifier" && right is not null && IsLiteral(right)
                && statement.Type == "return_statement"
                && statement.NamedChildren.Count() == 1 && IsLiteral(statement.NamedChildren.First()))
                Add(mappings, left.Text, node);
        }
        var mapping = mappings.Values.FirstOrDefault(group => group.Count >= 3
            && group.Select(n => n.GetChildForField("condition")!.GetChildForField("right")!.Text).Distinct().Count() >= 3
            && group.Select(n => n.Parent).Distinct().Count() == 1);
        if (mapping is not null)
            suggestions.Add(new RefactoringSuggestion("refactoring.consider-lookup",
                "Several simple equality checks on the same identifier return literals. If these cases only map values to results, consider a lookup after verifying equality, ordering, and fallback behavior; a switch alone does not necessarily reduce complexity.",
                CSharpCyclomaticComplexityRules.Range(mapping[0])));
        var duplicate = bodies.Values.FirstOrDefault(group => group.Count >= 2
            && group.Select(n => n.GetChildForField("condition")!.Text).Distinct().Count() >= 2);
        if (duplicate is not null)
            suggestions.Add(new RefactoringSuggestion("refactoring.consolidate-conditional",
                "Conditional bodies repeat exactly. Consider consolidating the repeated operation only if evaluation order, side effects, and execution count remain unchanged; test the affected paths. This may improve readability without reducing complexity.",
                CSharpCyclomaticComplexityRules.Range(duplicate[0])));
        return suggestions.AsReadOnly();
    }

    private static bool IsLiteral(Node node) => node.Type is "integer_literal" or "real_literal"
        or "string_literal" or "character_literal" or "boolean_literal" or "null_literal";

    private static void Add(Dictionary<string, List<Node>> groups, string key, Node node)
    {
        if (!groups.TryGetValue(key, out var group))
            groups.Add(key, group = new List<Node>());
        group.Add(node);
    }
}
