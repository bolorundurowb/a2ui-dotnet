using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Core;

namespace A2UI.Agent.Experimental;

internal sealed record ExperimentalNode(string Type, JsonObject Properties, List<ExperimentalNode> Children);

internal static class ExperimentalTree
{
    internal const int MaxDepth = 64;
    internal const int MaxCharacters = 1_048_576;

    internal static JsonObject Message(string kind, JsonObject payload) => new()
    {
        ["version"] = WireMessage.Version,
        [kind] = payload
    };

    internal static string CatalogId(CatalogRegistry catalogs, string? requested = null)
    {
        if (requested is not null && catalogs.TryGetDefinition(requested, out _))
            return requested;
        if (requested is null && catalogs.CatalogIds.Count == 1)
            return catalogs.CatalogIds.Single();
        throw new ExperimentalValidationException("Select a registered catalog.");
    }

    internal static JsonElement Properties(CatalogRegistry catalogs, string catalog, string type)
    {
        if (!catalogs.TryGetDefinition(catalog, out var definition) ||
            !definition.TryGetProperty("components", out var components) ||
            !components.TryGetProperty(type, out var schema))
            throw new ExperimentalValidationException($"Unknown component '{type}' in catalog '{catalog}'.");
        return schema.TryGetProperty("properties", out var properties) ? properties : default;
    }

    internal static bool IsReference(JsonElement schema, bool list)
    {
        if (schema.ValueKind != JsonValueKind.Object)
            return false;
        if (schema.TryGetProperty("$ref", out var reference))
        {
            var name = reference.GetString()!.Split('/')[^1];
            if (list ? name == "ChildList" : name is "Child" or "ComponentId")
                return true;
        }
        foreach (var keyword in new[] { "oneOf", "anyOf", "allOf" })
            if (schema.TryGetProperty(keyword, out var alternatives) && alternatives.EnumerateArray().Any(item => IsReference(item, list)))
                return true;
        return false;
    }

    internal static JsonArray Flatten(ExperimentalNode root, CatalogRegistry catalogs, string catalog)
    {
        var components = new JsonArray();
        var used = new HashSet<string>(StringComparer.Ordinal);
        Reserve(root, true);
        var sequence = 0;
        Visit(root, true);
        return components;

        void Reserve(ExperimentalNode node, bool first)
        {
            var id = node.Properties["id"]?.GetValue<string>() ?? (first ? "root" : null);
            if (id is not null && !used.Add(id))
                throw new ExperimentalValidationException($"Duplicate component ID '{id}'.");
            foreach (var child in node.Children)
                Reserve(child, false);
        }

        string Visit(ExperimentalNode node, bool first)
        {
            var id = node.Properties["id"]?.GetValue<string>() ?? (first ? "root" : GenerateId());
            var result = new JsonObject { ["id"] = id, ["component"] = node.Type };
            components.Add((JsonNode)result);
            var selected = node.Properties["@catalogId"]?.GetValue<string>() ?? catalog;
            var properties = Properties(catalogs, selected, node.Type);
            foreach (var (name, value) in node.Properties)
            {
                if (name == "id")
                    continue;
                if (name == "component")
                    throw new ExperimentalValidationException("Component type comes from the form or tag.");
                result.Add(name, value?.DeepClone());
            }
            if (node.Children.Count == 0)
                return id;
            var keys = properties.ValueKind == JsonValueKind.Object ? properties.EnumerateObject().ToArray() : [];
            var single = keys.Where(property => IsReference(property.Value, false)).Select(property => property.Name).FirstOrDefault();
            var many = keys.Where(property => IsReference(property.Value, true)).Select(property => property.Name).FirstOrDefault();
            var useSingle = node.Children.Count == 1 && single is not null && !result.ContainsKey(single);
            var target = useSingle ? single : many;
            if (target is null || result.ContainsKey(target))
                throw new ExperimentalValidationException($"Component '{node.Type}' has no available property for its nested children.");
            var ids = node.Children.Select(child => Visit(child, false)).ToArray();
            result.Add(target, useSingle ? JsonValue.Create(ids[0]) : new JsonArray(ids.Select(id => (JsonNode?)JsonValue.Create(id)).ToArray()));
            return id;
        }

        string GenerateId()
        {
            string result;
            do { result = FormattableString.Invariant($"child_{++sequence}"); } while (!used.Add(result));
            return result;
        }
    }

    internal static ExperimentalNode Expand(JsonElement entries, CatalogRegistry catalogs, string catalog)
    {
        var components = entries.EnumerateArray().ToDictionary(item => item.GetProperty("id").GetString()!, StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var root = Visit("root", 0);
        if (!JsonNode.DeepEquals(Flatten(root, catalogs, catalog), JsonNode.Parse(entries.GetRawText())))
            throw new ArgumentException("The components must be a single representable tree in parent-first order.", nameof(entries));
        return root;

        ExperimentalNode Visit(string id, int depth)
        {
            if (depth >= MaxDepth || !components.TryGetValue(id, out var component) || !visited.Add(id))
                throw new ArgumentException("The components must form a bounded tree with a root.", nameof(entries));
            var type = component.GetProperty("component").GetString()!;
            var selected = component.TryGetProperty("@catalogId", out var explicitCatalog) ? explicitCatalog.GetString()! : catalog;
            var schema = Properties(catalogs, selected, type);
            var props = new JsonObject { ["id"] = id };
            var children = new List<ExperimentalNode>();
            foreach (var property in component.EnumerateObject())
            {
                if (property.Name is "id" or "component")
                    continue;
                if (schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty(property.Name, out var definition))
                {
                    if (IsReference(definition, false) && property.Value.ValueKind == JsonValueKind.String)
                    {
                        children.Add(Visit(property.Value.GetString()!, depth + 1));
                        continue;
                    }
                    if (IsReference(definition, true) && property.Value.ValueKind == JsonValueKind.Array && property.Value.GetArrayLength() != 0)
                    {
                        foreach (var child in property.Value.EnumerateArray())
                            children.Add(Visit(child.GetString()!, depth + 1));
                        continue;
                    }
                }
                props.Add(property.Name, JsonNode.Parse(property.Value.GetRawText()));
            }
            return new(type, props, children);
        }
    }

    internal static A2uiDiagnostic? Compile(string source, CatalogRegistry catalogs,
        Func<JsonArray> read, out IReadOnlyList<WireMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(catalogs);
        messages = Array.Empty<WireMessage>();
        if (source.Length > MaxCharacters)
            return new("ResourceLimit", "", "The inference block exceeds the size limit.");
        try
        {
            var input = read();
            return DirectJson.Compile(input.ToJsonString(), catalogs, out messages);
        }
        catch (ExperimentalValidationException error)
        {
            return new("ValidationError", "", error.Message);
        }
        catch (Exception error) when (error is FormatException or JsonException)
        {
            return new("ParseError", "", error.Message);
        }
        catch (InvalidOperationException)
        {
            return new("ValidationError", "", "An inference property has an incompatible value.");
        }
    }

    internal static void RequireFields(JsonElement payload, params string[] fields)
    {
        foreach (var property in payload.EnumerateObject())
            if (!fields.Contains(property.Name, StringComparer.Ordinal))
                throw new ArgumentException($"The format cannot represent '{property.Name}'.", nameof(payload));
    }
}

internal sealed class ExperimentalValidationException(string message) : ArgumentException(message);
