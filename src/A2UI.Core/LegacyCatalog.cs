using System.Text.Json;
using System.Text.Json.Nodes;

namespace A2UI.Core;

/// <summary>An owned A2UI 0.9 or 0.9.1 catalogue with offline component validation.</summary>
public sealed partial class LegacyCatalog
{
    private readonly SchemaValidator _validator;
    private readonly JsonElement _validationDocument;

    internal static bool IsCommonReference(string reference, string pointer) =>
        reference is "common_types.json" or "https://a2ui.org/specification/v0_9/common_types.json" ||
        reference.Length == 0 && pointer is "/$defs/ComponentId" or "/$defs/ChildList";

    internal bool MatchesBranch(JsonElement value, JsonElement schema) => _validator.Validate(value, schema, _validationDocument) is null;

    internal bool TryGetComponentSchema(string type, out JsonElement schema)
    {
        schema = default;
        return Definition.TryGetProperty("components", out var components) && components.TryGetProperty(type, out schema);
    }

    private LegacyCatalog(JsonElement definition)
    {
        Definition = definition;
        var document = JsonNode.Parse(definition.GetRawText())!.AsObject();
        var definitions = document["$defs"] as JsonObject ?? new JsonObject();
        foreach (var common in ProtocolSchemas.CommonTypesV091.GetProperty("$defs").EnumerateObject())
            if (!definitions.ContainsKey(common.Name))
                definitions[common.Name] = new JsonObject { ["$ref"] = "common_types.json#/$defs/" + common.Name };
        if (!definitions.ContainsKey("anyFunction"))
        {
            var choices = new JsonArray();
            if (document["functions"] is JsonObject functions)
                foreach (var (name, _) in functions)
                    choices.Add((JsonNode)new JsonObject { ["$ref"] = "#" + WireJson.Path("/functions", name) });
            definitions["anyFunction"] = choices.Count == 0 ? JsonValue.Create(false) : new JsonObject { ["oneOf"] = choices };
        }
        if (!document.ContainsKey("$defs"))
            document["$defs"] = definitions;
        _validationDocument = ProtocolSchemas.Parse(document.ToJsonString());
        _validator = new(reference => reference switch
        {
            "common_types.json" or "https://a2ui.org/specification/v0_9/common_types.json" => ProtocolSchemas.CommonTypesV091,
            "catalog.json" => _validationDocument,
            _ => null
        });
    }

    /// <summary>The original catalogue document, including declared schema references and version metadata.</summary>
    public JsonElement Definition { get; }

    /// <summary>Loads a legacy catalogue from UTF-8 JSON.</summary>
    /// <param name="utf8">The complete catalogue document.</param>
    /// <param name="catalog">The owned catalogue on success.</param>
    /// <param name="diagnostic">The reason loading failed, if any.</param>
    /// <returns>Whether the document was loaded.</returns>
    public static bool TryLoad(ReadOnlyMemory<byte> utf8, out LegacyCatalog? catalog, out A2uiDiagnostic? diagnostic)
    {
        return TryLoad(utf8, null, out catalog, out diagnostic);
    }

    /// <summary>Loads a legacy catalogue using an optional host-assigned catalogue ID.</summary>
    /// <param name="utf8">The complete UTF-8 catalogue document.</param>
    /// <param name="catalogId">The host-assigned ID, or null to keep the document ID.</param>
    /// <param name="catalog">The owned catalogue on success.</param>
    /// <param name="diagnostic">The reason loading failed, if any.</param>
    /// <returns>Whether the document was loaded.</returns>
    public static bool TryLoad(ReadOnlyMemory<byte> utf8, string? catalogId, out LegacyCatalog? catalog, out A2uiDiagnostic? diagnostic)
    {
        catalog = null;
        if (!WireJson.TryReadMessage(utf8, WireMessage.DefaultMaxEncodedBytes, out var definition, out diagnostic))
            return false;
        if (!WireJson.IsObject(definition) || (catalogId is null
            ? !definition.TryGetProperty("catalogId", out var id) || id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString())
            : string.IsNullOrWhiteSpace(catalogId)))
        {
            diagnostic = new("CatalogError", "/catalogId", "Expected a catalogue ID.");
            return false;
        }
        if (definition.TryGetProperty("protocolVersion", out var version) &&
            (version.ValueKind != JsonValueKind.String || version.GetString() is not ("v0.9" or "v0.9.1" or "0.9" or "0.9.1")))
        {
            diagnostic = new("CatalogError", "/protocolVersion", "Expected A2UI 0.9 or 0.9.1.");
            return false;
        }

        if (definition.TryGetProperty("$id", out var schemaId) && schemaId.ValueKind != JsonValueKind.String)
        {
            diagnostic = new("CatalogError", "/$id", "Expected a schema ID string.");
            return false;
        }

        foreach (var field in new[] { "components", "functions", "$defs" })
        {
            if (!definition.TryGetProperty(field, out var map))
                continue;
            if (!WireJson.IsObject(map))
            {
                diagnostic = new("CatalogError", "/" + field, "Expected a map of schemas.");
                return false;
            }
            foreach (var entry in map.EnumerateObject())
                if (SchemaValidator.CheckSchema(entry.Value, WireJson.Path("/" + field, entry.Name)) is { } problem)
                {
                    diagnostic = problem with { Code = "CatalogError" };
                    return false;
                }
        }
        if (catalogId is not null)
        {
            var assigned = JsonNode.Parse(definition.GetRawText())!.AsObject();
            assigned["catalogId"] = catalogId;
            definition = ProtocolSchemas.Parse(assigned.ToJsonString());
        }
        catalog = new(definition);
        return true;
    }

    /// <summary>Writes the loaded catalogue as JSON, retaining its original fields.</summary>
    /// <returns>The JSON catalogue document.</returns>
    public string ToJson() => Definition.GetRawText();

    internal A2uiDiagnostic? ValidateTheme(JsonElement theme)
    {
        if (Definition.TryGetProperty("$defs", out var definitions) && definitions.TryGetProperty("theme", out var schema) ||
            Definition.TryGetProperty("theme", out schema))
            return _validator.Validate(theme, schema, _validationDocument);
        return WireJson.IsObject(theme) ? null : new("ValidationError", "/theme", "Expected a theme object.");
    }

    /// <summary>Validates a complete component and any nested calls against this catalogue.</summary>
    /// <param name="component">The component, including its ID and type.</param>
    /// <returns>A diagnostic on validation failure, or null on success.</returns>
    public A2uiDiagnostic? ValidateComponent(JsonElement component)
    {
        if (!WireJson.IsObject(component) || !component.TryGetProperty("component", out var type) ||
            type.ValueKind != JsonValueKind.String)
            return new("ValidationError", "/component", "Expected a component type.");
        if (!component.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String)
            return new("ValidationError", "/id", "Expected a component ID.");
        var name = type.GetString()!;
        if (!TryGetComponentSchema(name, out var schema))
            return new("ValidationError", "/component", $"Unknown component type '{name}'.");
        if (Definition.TryGetProperty("$defs", out var definitions) && definitions.TryGetProperty("anyComponent", out var union))
            return _validator.Validate(component, schema, _validationDocument) ?? _validator.Validate(component, union, _validationDocument);

        // Custom component schemas describe properties. The wire envelope owns the ID and type.
        if (schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("additionalProperties", out var additional) &&
            additional.ValueKind == JsonValueKind.False)
        {
            var payload = JsonNode.Parse(component.GetRawText())!.AsObject();
            if (!schema.TryGetProperty("properties", out var fields) || !fields.TryGetProperty("id", out _))
                payload.Remove("id");
            if ((!schema.TryGetProperty("properties", out fields) || !fields.TryGetProperty("component", out _)) &&
                (!schema.TryGetProperty("required", out var required) || !required.EnumerateArray().Any(field => field.ValueEquals("component"))))
                payload.Remove("component");
            return _validator.Validate(ProtocolSchemas.Parse(payload.ToJsonString()), schema, _validationDocument);
        }
        return _validator.ValidateComponent(component, schema, _validationDocument, ProtocolSchemas.CommonTypesV091, null);
    }
}
