using TreeSitter;

namespace CodeHealth.Analyzer.Languages.CSharp;

internal static class CSharpDuplicationExtractor
{
    internal static MetricAvailability Availability(string status, string? explanation = null) =>
        new(status, explanation, "duplication", "csharp-token-duplication-v1");

    internal static DuplicationSnapshot Extract(Node root, CancellationToken cancellationToken)
    {
        var segments = new List<IReadOnlyList<DuplicationToken>>();
        var pending = new Stack<Node>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = pending.Pop();
            if (CSharpFunctionDiscovery.IsFunction(node) && !node.HasError)
            {
                var bodies = node.NamedChildren.Where(c => c.Type is "block" or "arrow_expression_clause").ToArray();
                if (node.Type is "lambda_expression" or "anonymous_method_expression")
                {
                    var body = node.GetChildForField("body");
                    bodies = body is null ? Array.Empty<Node>() : new[] { body };
                }
                foreach (var body in bodies)
                    ExtractBody(body, segments, cancellationToken);
            }
            // Discover nested functions even when their enclosing function is damaged.
            foreach (var child in node.NamedChildren.Reverse())
                pending.Push(child);
        }

        // Consecutive top-level statements belong to a single executable region.
        var topLevel = new List<DuplicationToken>();
        foreach (var statement in root.NamedChildren)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (statement.Type == "comment")
                continue;
            if (statement.Type != "global_statement" || statement.HasError
                || statement.NamedChildren.Any(CSharpFunctionDiscovery.IsFunction))
            {
                Flush(topLevel, segments);
                continue;
            }
            ExtractNodes(new[] { statement }, topLevel, segments, cancellationToken);
        }
        Flush(topLevel, segments);
        return new DuplicationSnapshot(segments.AsReadOnly());
    }

    private static void ExtractBody(Node body, List<IReadOnlyList<DuplicationToken>> segments,
        CancellationToken cancellationToken)
    {
        var roots = body.Type switch
        {
            "block" => body.Children.Where(c => c.Type is not "{" and not "}"),
            "arrow_expression_clause" => body.NamedChildren,
            _ => new[] { body }
        };
        var tokens = new List<DuplicationToken>();
        ExtractNodes(roots, tokens, segments, cancellationToken);
        Flush(tokens, segments);
    }

    private static void ExtractNodes(IEnumerable<Node> roots, List<DuplicationToken> tokens,
        List<IReadOnlyList<DuplicationToken>> segments, CancellationToken cancellationToken)
    {
        var pending = new Stack<Node>(roots.Reverse());
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = pending.Pop();
            if (node.Type == "comment")
                continue;
            if (CSharpFunctionDiscovery.IsFunction(node) || node.HasError || node.IsMissing)
            {
                Flush(tokens, segments);
                continue;
            }
            var children = node.Children.ToArray();
            if (children.Length > 0 && node.Type is not
                ("string_literal" or "verbatim_string_literal" or "raw_string_literal"
                or "interpolated_string_expression" or "character_literal"))
            {
                foreach (var child in children.Reverse())
                    pending.Push(child);
                continue;
            }
            var start = node.StartPosition;
            var end = node.EndPosition;
            if (start.Row == end.Row && start.Column == end.Column)
                continue;
            tokens.Add(new DuplicationToken(node.Type, node.Text,
                new SourcePosition(start.Row, start.Column), new SourcePosition(end.Row, end.Column)));
        }
    }

    private static void Flush(List<DuplicationToken> tokens, List<IReadOnlyList<DuplicationToken>> segments)
    {
        if (tokens.Count > 0)
            segments.Add(tokens.ToArray());
        tokens.Clear();
    }
}
