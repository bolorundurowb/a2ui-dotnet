namespace A2UI.Core;

internal static partial class ComponentGraph
{
    internal static A2uiDiagnostic? ValidateLegacy(SurfaceSnapshot snapshot, LegacyCatalog catalogue, bool progressive = false)
    {
        const string path = "/updateComponents/components";
        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        foreach (var (id, component) in snapshot.Components)
        {
            var type = component.GetProperty("component").GetString()!;
            if (!catalogue.TryGetComponentSchema(type, out var schema))
                return new("unknownCatalogItem", path, $"Unknown component type '{type}'.");
            var edges = new List<Edge>();
            Collect(component, schema, catalogue.Definition, "", edges, 0, null, null, catalogue);
            nodes.Add(id, new(type, schema, edges, path, null));
        }

        var root = snapshot.RootComponentId;
        if (!progressive && !nodes.ContainsKey(root))
            return new("missingRoot", path, "Missing root component.");
        foreach (var (id, node) in nodes)
            foreach (var edge in node.Edges)
                if (!progressive && !nodes.ContainsKey(edge.Id))
                    return new("danglingReference", edge.Path, $"Dangling reference: '{id}' references non-existent component '{edge.Id}' in field '{ToField(edge.Path)}'.");
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);
        if (nodes.ContainsKey(root) && Visit(root, nodes, depths, path, 0, CancellationToken.None) is { } error)
            return error.Code switch
            {
                "circularReference" when error.Message.StartsWith("Self-reference", StringComparison.Ordinal) =>
                    error with { Message = "Circular reference detected: " + error.Message },
                "circularReference" => error with { Message = "Circular reference detected. " + error.Message },
                _ => error
            };
        foreach (var id in nodes.Keys)
        {
            if (depths.ContainsKey(id))
                continue;
            if (!progressive)
                return new("orphanComponent", path, $"Orphaned component '{id}' is not reachable from '{root}'.");
            if (Visit(id, nodes, depths, path, 0, CancellationToken.None) is { } unreachableError)
                return unreachableError;
        }
        return null;
    }

    internal static bool LegacyHasChildren(System.Text.Json.JsonElement component, LegacyCatalog catalogue) =>
        GetLegacyChildren(component, catalogue).Count != 0;

    internal static IReadOnlyList<Edge> GetLegacyChildren(System.Text.Json.JsonElement component, LegacyCatalog catalogue)
    {
        if (!catalogue.TryGetComponentSchema(component.GetProperty("component").GetString()!, out var schema))
            return [];
        var edges = new List<Edge>();
        Collect(component, schema, catalogue.Definition, "", edges, 0, null, null, catalogue);
        return edges;
    }

    private static string ToField(string path)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var output = new System.Text.StringBuilder();
        foreach (var segment in segments)
        {
            if (int.TryParse(segment, out _))
                output.Append('[').Append(segment).Append(']');
            else
            {
                if (output.Length > 0)
                    output.Append('.');
                output.Append(segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal));
            }
        }
        return output.ToString();
    }
}
