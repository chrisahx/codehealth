using TreeSitter;

namespace CodeHealth.Analyzer.Languages.CSharp;

internal static class CSharpCyclomaticComplexityRules
{
    internal static SourceRange Range(Node node) => new(
        new SourcePosition(node.StartPosition.Row, node.StartPosition.Column),
        new SourcePosition(node.EndPosition.Row, node.EndPosition.Column));

    internal static IEnumerable<Node> Walk(IEnumerable<Node> roots, CancellationToken cancellationToken)
    {
        var pending = new Stack<Node>(roots.Reverse());
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = pending.Pop();
            // The discovery pass owns these separate units.
            if (CSharpFunctionDiscovery.IsFunction(node))
                continue;
            yield return node;
            foreach (var child in node.Children.Reverse())
                pending.Push(child);
        }
    }

    internal static IReadOnlyList<DecisionEvidence> Decisions(IReadOnlyList<Node> nodes,
        CancellationToken cancellationToken)
    {
        var decisions = new List<DecisionEvidence>();
        foreach (var node in nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var kind = DecisionKind(node);
            if (kind is not null)
                decisions.Add(new DecisionEvidence(kind, Range(node)));
        }
        return decisions.AsReadOnly();
    }

    private static string? DecisionKind(Node node) => node.Type switch
    {
        "if_statement" => "if",
        "for_statement" or "foreach_statement" or "while_statement" or "do_statement" => "loop",
        "catch_clause" => "catch",
        "conditional_expression" => "conditional",
        "binary_expression" when node.Children.Any(c => c.Type is "&&" or "||") => "short-circuit",
        "and_pattern" or "or_pattern" => "pattern",
        "when_clause" => "guard",
        // Count shared statement bodies once, not once per label.
        "switch_section" when IsCountedSwitchSection(node) => "switch-alternative",
        "switch_expression_arm" when !IsDefaultArm(node) => "switch-alternative",
        _ => null,
    };

    private static bool HasSwitchBody(Node section) => section.NamedChildren.Any(c =>
        c.Type == "block" || c.Type.EndsWith("_statement", StringComparison.Ordinal));

    private static bool IsCountedSwitchSection(Node node)
    {
        // This grammar emits a separate section for each label, including labels
        // sharing a body. Charge only the final section of each shared group.
        if (!HasSwitchBody(node))
            return false;
        if (node.Children.Any(c => c.Type == "case"))
            return true;
        var previous = node.PreviousNamedSibling;
        while (previous?.Type == "switch_section" && !HasSwitchBody(previous))
        {
            if (previous.Children.Any(c => c.Type == "case"))
                return true;
            previous = previous.PreviousNamedSibling;
        }
        return false;
    }

    private static bool IsDefaultArm(Node node)
    {
        var pattern = node.NamedChildren.FirstOrDefault();
        return pattern?.Text == "_" && !node.NamedChildren.Any(c => c.Type == "when_clause");
    }
}
