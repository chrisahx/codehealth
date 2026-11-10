using TreeSitter;

namespace CodeHealth.Analyzer.Languages.CSharp;

internal static class CSharpFunctionLineCountRules
{
    internal static MetricAvailability Availability(string status, string? explanation = null) =>
        new(status, explanation, "functionLineCount", "csharp-function-line-count-v1");

    internal static int Count(IEnumerable<Node> bodies, CancellationToken token)
    {
        var rows = new HashSet<int>();
        foreach (var body in bodies)
        {
            token.ThrowIfCancellationRequested();
            if (body.Type == "constructor_initializer")
                continue;
            // Strip only this function's delimiters, not nested block braces.
            IEnumerable<Node> roots = body.Type switch
            {
                "block" => body.Children.Where(c => c.Type is not "{" and not "}"),
                "arrow_expression_clause" => body.NamedChildren,
                _ => new[] { body }
            };
            var pending = new Stack<Node>(roots.Reverse());
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                var node = pending.Pop();
                if (node.Type == "comment")
                    continue;
                var children = node.Children.ToArray();
                // A literal's occupied rows include its content, even blank lines.
                // Do not lose multiline literal whitespace by descending into tokens.
                if (children.Length > 0 && node.Type is not
                    ("string_literal" or "verbatim_string_literal" or "raw_string_literal" or "interpolated_string_expression"))
                {
                    foreach (var child in children.Reverse())
                        pending.Push(child);
                    continue;
                }
                var start = node.StartPosition;
                var end = node.EndPosition;
                if (start.Row == end.Row && start.Column == end.Column)
                    continue;
                var lastRow = end.Column == 0 ? end.Row - 1 : end.Row;
                for (var row = start.Row; row <= lastRow; row++)
                {
                    token.ThrowIfCancellationRequested();
                    rows.Add(row);
                }
            }
        }
        return rows.Count;
    }
}
