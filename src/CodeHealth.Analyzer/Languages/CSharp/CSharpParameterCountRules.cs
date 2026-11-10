using TreeSitter;

namespace CodeHealth.Analyzer.Languages.CSharp;

internal static class CSharpParameterCountRules
{
    internal static MetricAvailability Availability(string status, string? explanation = null) =>
        new(status, explanation, "parameterCount", "csharp-parameter-count-v1");

    internal static int? Count(Node? function, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Synthetic units and accessors have no explicitly declared function parameters.
        if (function is null || function.Type is "accessor_declaration" or "property_declaration" or "indexer_declaration")
            return 0;
        var parameters = function.GetChildForField("parameters");
        if (parameters is null)
            return function.Type == "anonymous_method_expression" ? null : 0;
        if (parameters.Type is "implicit_parameter" or "identifier")
            return 1;
        // This bundled grammar flattens a trailing params array into the list's
        // type/name fields rather than wrapping it in a parameter node.
        var count = parameters.GetChildForField("name") is null ? 0 : 1;
        foreach (var child in parameters.NamedChildren)
        {
            token.ThrowIfCancellationRequested();
            if (child.Type is "parameter" or "implicit_parameter")
                count++;
        }
        return count;
    }
}
