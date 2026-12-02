using System.Text.Json;
using System.Text.Json.Nodes;

namespace A2UI.Core;

/// <summary>Builds the renderer capability metadata used by A2UI 0.9 and 0.9.1.</summary>
public static class RendererCapabilitiesV091
{
    private static readonly SchemaValidator Validator = new(ProtocolSchemas.Resolve);

    /// <summary>Encodes available catalogue IDs and optionally their inline definitions.</summary>
    /// <param name="catalogues">Ordered catalogue records containing a <c>catalogId</c> and optional component, function and theme schemas.</param>
    /// <param name="includeInlineCatalogues">Include schemas when the agent accepts inline catalogues.</param>
    /// <param name="metadata">The owned capabilities object on success. Both wire versions use the <c>v0.9</c> metadata key.</param>
    /// <returns>A diagnostic if the catalogue records cannot be encoded.</returns>
    public static A2uiDiagnostic? Create(IEnumerable<JsonElement> catalogues, bool includeInlineCatalogues, out JsonElement metadata)
    {
        ArgumentNullException.ThrowIfNull(catalogues);
        metadata = default;
        var ids = new JsonArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var inline = new JsonArray();
        foreach (var catalogue in catalogues)
        {
            if (catalogue.ValueKind != JsonValueKind.Object || !catalogue.TryGetProperty("catalogId", out var id) ||
                id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()) || !seen.Add(id.GetString()!))
                return new("ValidationError", "/catalogId", "Expected a unique catalogue ID.");
            ids.Add((JsonNode?)JsonValue.Create(id.GetString()));
            if (!includeInlineCatalogues)
                continue;

            var source = JsonNode.Parse(catalogue.GetRawText())!.AsObject();
            var entry = new JsonObject { ["catalogId"] = id.GetString() };
            if (source.TryGetPropertyValue("components", out var components))
            {
                if (components is not JsonObject componentMap)
                    return new("ValidationError", "/components", "Expected a map of component schemas.");
                var schemas = new JsonObject();
                foreach (var (name, schema) in componentMap)
                {
                    if (schema is not JsonObject definition ||
                        definition.ContainsKey("properties") && definition["properties"] is not JsonObject ||
                        definition.ContainsKey("required") && definition["required"] is not JsonArray)
                        return new("ValidationError", WireJson.Path("/components", name), "Expected a component object schema.");

                    var properties = definition["properties"]?.DeepClone().AsObject() ?? new JsonObject();
                    properties["component"] = new JsonObject { ["const"] = name };
                    var required = new JsonArray("component");
                    if (definition["required"] is JsonArray fields)
                        foreach (var field in fields)
                        {
                            if (field is not JsonValue value || !value.TryGetValue<string>(out var fieldName))
                                return new("ValidationError", WireJson.Path("/components", name), "Expected string property names.");
                            if (fieldName != "component")
                                required.Add((JsonNode?)JsonValue.Create(fieldName));
                        }

                    var component = definition.DeepClone().AsObject();
                    if (component["type"]?.GetValueKind() == JsonValueKind.String &&
                        component["type"]!.GetValue<string>() == "object")
                        component.Remove("type");
                    component["properties"] = properties;
                    component["required"] = required;
                    schemas[name] = new JsonObject
                    {
                        ["allOf"] = new JsonArray(
                            new JsonObject { ["$ref"] = "common_types.json#/$defs/ComponentCommon" },
                            component)
                    };
                }
                entry["components"] = schemas;
            }
            if (source.TryGetPropertyValue("functions", out var functions))
            {
                if (functions is not JsonObject functionMap)
                    return new("ValidationError", "/functions", "Expected a map of function signatures.");
                var signatures = new JsonArray();
                foreach (var (name, function) in functionMap)
                {
                    if (function is not JsonObject definition)
                        return new("ValidationError", WireJson.Path("/functions", name), "Expected a function signature.");
                    var signature = definition.DeepClone().AsObject();
                    signature["name"] = name;
                    signatures.Add((JsonNode)signature);
                }
                entry["functions"] = signatures;
            }
            if (source.TryGetPropertyValue("theme", out var theme))
            {
                if (theme is not JsonObject themeSchema || themeSchema["properties"] is not JsonObject properties)
                    return new("ValidationError", "/theme", "Expected a theme schema with a map of properties.");
                entry["theme"] = properties.DeepClone();
            }
            inline.Add((JsonNode)entry);
        }

        var capabilities = new JsonObject { ["supportedCatalogIds"] = ids };
        if (inline.Count > 0)
            capabilities["inlineCatalogs"] = inline;
        var encoded = ProtocolSchemas.Parse(new JsonObject { ["v0.9"] = capabilities }.ToJsonString());
        var schemaDocument = ProtocolSchemas.ClientCapabilitiesV091;
        if (Validator.Validate(encoded, schemaDocument, schemaDocument) is { } diagnostic)
            return diagnostic;
        metadata = encoded;
        return null;
    }
}
