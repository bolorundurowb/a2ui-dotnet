using System.Text.Json;

namespace A2UI.Core;

/// <summary>An owned A2UI 0.9 or 0.9.1 catalogue with offline component validation.</summary>
public sealed class LegacyCatalog
{
    private readonly SchemaValidator _validator;

    private LegacyCatalog(JsonElement definition)
    {
        Definition = definition;
        _validator = new(reference => reference switch
        {
            "common_types.json" or "https://a2ui.org/specification/v0_9/common_types.json" => ProtocolSchemas.CommonTypesV091,
            "catalog.json" => Definition,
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
        catalog = null;
        if (!WireJson.TryReadMessage(utf8, WireMessage.DefaultMaxEncodedBytes, out var definition, out diagnostic))
            return false;
        if (!WireJson.IsObject(definition) || !definition.TryGetProperty("catalogId", out var id) ||
            id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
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
        catalog = new(definition);
        return true;
    }

    /// <summary>Writes the loaded catalogue as JSON, retaining its original fields.</summary>
    /// <returns>The JSON catalogue document.</returns>
    public string ToJson() => Definition.GetRawText();

    internal A2uiDiagnostic? ValidateTheme(JsonElement theme)
    {
        if (!Definition.TryGetProperty("$defs", out var definitions) || !definitions.TryGetProperty("theme", out var schema))
            return WireJson.IsObject(theme) ? null : new("ValidationError", "/theme", "Expected a theme object.");
        return _validator.Validate(theme, schema, Definition);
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
        if (!Definition.TryGetProperty("components", out var components) || !components.TryGetProperty(name, out var schema))
            return new("ValidationError", "/component", $"Unknown component type '{name}'.");
        if (Definition.TryGetProperty("$defs", out var definitions) && definitions.TryGetProperty("anyComponent", out var union))
            return _validator.Validate(component, schema, Definition) ?? _validator.Validate(component, union, Definition);

        return _validator.ValidateComponent(component, schema, Definition, ProtocolSchemas.CommonTypesV091, null);
    }
}
