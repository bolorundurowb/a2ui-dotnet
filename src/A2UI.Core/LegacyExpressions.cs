using System.Text.Json;
using System.Text.Json.Nodes;

namespace A2UI.Core;

/// <summary>Resolves A2UI 0.9 and 0.9.1 data bindings and catalogue-local calls.</summary>
public static class LegacyExpressions
{
    /// <summary>Resolves legacy data bindings in a JSON value against a live surface snapshot.</summary>
    /// <param name="surface">The snapshot supplying the data model.</param>
    /// <param name="scope">The absolute data scope. Use "/" outside a collection.</param>
    /// <param name="value">The value to resolve.</param>
    /// <param name="resolved">An owned JSON value on success.</param>
    /// <returns>A diagnostic if a binding is invalid or cannot be resolved.</returns>
    public static A2uiDiagnostic? ResolveBindings(SurfaceSnapshot surface, string scope, JsonElement value, out JsonElement resolved)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(scope);
        resolved = default;
        if (value.ValueKind == JsonValueKind.Undefined)
            return new("ExpressionError", "", "Expected a JSON value.");
        if (ResolveNode(surface, scope, value, "", out var node) is { } error)
            return error;
        resolved = ProtocolSchemas.Parse(node?.ToJsonString() ?? "null");
        return null;
    }

    /// <summary>Evaluates a legacy call in the surface catalogue.</summary>
    /// <param name="catalog">The catalogue already selected for the surface.</param>
    /// <param name="surface">The snapshot supplying the data model.</param>
    /// <param name="scope">The absolute data scope. Use "/" outside a collection.</param>
    /// <param name="call">A legacy object with a <c>call</c> name and optional <c>args</c>.</param>
    /// <param name="result">The value returned by a declared Basic Catalogue function, or an undefined value on failure.</param>
    /// <returns>A diagnostic when the function is unavailable or cannot be evaluated.</returns>
    public static A2uiDiagnostic? EvaluateBasicFunction(LegacyCatalog catalog, SurfaceSnapshot surface, string scope,
        JsonElement call, out JsonElement result)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(scope);
        result = default;
        if (!WireJson.IsObject(call) || !call.TryGetProperty("call", out var function) || function.ValueKind != JsonValueKind.String)
            return new("ExpressionError", "/call", "Expected a function name.");
        var name = function.GetString()!;
        if (!catalog.Definition.TryGetProperty("functions", out var functions) || !functions.TryGetProperty(name, out _) ||
            !BasicFunctions.Names.Contains(name, StringComparer.Ordinal))
            return new("ExpressionError", "/call", $"Function '{name}' is unavailable in the surface catalogue.");
        var args = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (call.TryGetProperty("args", out var supplied))
        {
            if (!WireJson.IsObject(supplied))
                return new("ExpressionError", "/args", "Expected an argument object.");
            foreach (var argument in supplied.EnumerateObject())
            {
                if (ResolveBindings(surface, scope, argument.Value, out var value) is { } error)
                    return error with { Path = WireJson.Path("/args", argument.Name) + error.Path };
                args.Add(argument.Name, value);
            }
        }
        return BasicFunctions.TryInvoke(name, args, out result, out var problem) ? null : problem;
    }

    private static A2uiDiagnostic? ResolveNode(SurfaceSnapshot surface, string scope, JsonElement value, string path, out JsonNode? result)
    {
        result = null;
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (value.TryGetProperty("path", out var binding) && value.EnumerateObject().Count() == 1)
            {
                if (binding.ValueKind != JsonValueKind.String || !surface.TryGetScopedData(scope, binding.GetString()!, out var target))
                    return new("ExpressionError", path, "The data binding could not be resolved.");
                result = JsonNode.Parse(target.GetRawText());
                return null;
            }
            var members = new JsonObject();
            foreach (var member in value.EnumerateObject())
            {
                if (ResolveNode(surface, scope, member.Value, WireJson.Path(path, member.Name), out var child) is { } error)
                    return error;
                members[member.Name] = child;
            }
            result = members;
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            var items = new JsonArray();
            foreach (var item in value.EnumerateArray())
            {
                var pointer = WireJson.Path(path, items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (ResolveNode(surface, scope, item, pointer, out var child) is { } error)
                    return error;
                items.Add(child);
            }
            result = items;
        }
        else
            result = JsonNode.Parse(value.GetRawText());
        return null;
    }
}
