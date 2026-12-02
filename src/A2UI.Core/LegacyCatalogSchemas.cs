using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace A2UI.Core;

public sealed partial class LegacyCatalog
{
    /// <summary>Gets the SDK's pinned A2UI 0.9 Basic Catalogue.</summary>
    public static LegacyCatalog BasicV09 => BuiltIn.V09;

    /// <summary>Gets the declared legacy version, defaulting to v0.9 for unversioned catalogue documents.</summary>
    public string ProtocolVersion => Definition.TryGetProperty("protocolVersion", out var version) ? version.GetString()! : "v0.9";

    /// <summary>Exports a validation document with shared legacy schema references resolved within the document.</summary>
    /// <param name="schema">The owned self-contained document on success.</param>
    /// <returns>A diagnostic if a schema reference cannot be resolved offline.</returns>
    public A2uiDiagnostic? CreateStandaloneSchema(out JsonElement schema)
    {
        schema = default;
        var document = JsonNode.Parse(_validationDocument.GetRawText())!.AsObject();
        var definitions = document["$defs"]!.AsObject();
        var key = "A2uiCommonTypes";
        while (definitions.ContainsKey(key))
            key += "_";
        var prefix = "#/$defs/" + key;
        var common = JsonNode.Parse(ProtocolSchemas.CommonTypesV091.GetProperty("$defs").GetRawText())!.AsObject();
        var documentUri = document["$id"]?.GetValue<string>();
        foreach (var node in References(common))
        {
            var reference = node["$ref"]!.GetValue<string>();
            if (reference.StartsWith("#/$defs/", StringComparison.Ordinal))
                node["$ref"] = prefix + reference["#/$defs".Length..];
            else if (reference.StartsWith("catalog.json#", StringComparison.Ordinal))
                node["$ref"] = reference["catalog.json".Length..];
        }

        foreach (var node in References(document))
        {
            var reference = node["$ref"]!.GetValue<string>();
            var parts = reference.Split('#', 2);
            if (parts.Length == 2 && parts[1].StartsWith("/$defs/", StringComparison.Ordinal) &&
                (parts[0] is "common_types.json" or "https://a2ui.org/specification/v0_9/common_types.json"))
                node["$ref"] = prefix + parts[1]["/$defs".Length..];
            else if (parts.Length == 2 && (parts[0] == documentUri || parts[0] == "catalog.json"))
                node["$ref"] = "#" + parts[1];
        }
        // Shared definitions reference the catalogue's function union. An empty function group accepts no calls.
        if (!definitions.ContainsKey("anyFunction"))
            definitions["anyFunction"] = false;
        definitions[key] = common;
        var result = ProtocolSchemas.Parse(document.ToJsonString());
        foreach (var node in References(document))
        {
            var reference = node["$ref"]!.GetValue<string>();
            if (!reference.StartsWith('#') || !SchemaValidator.TryResolvePointer(result, reference[1..], out _))
                return new("CatalogError", "", $"Unresolved schema reference '{reference}'.");
        }
        schema = result;
        return null;
    }

    /// <summary>Exports the flattened legacy catalogue schema with its referenced common types.</summary>
    /// <returns>The owned validation schema.</returns>
    /// <exception cref="InvalidOperationException">A catalogue mixin contains a circular reference.</exception>
    public JsonElement CreateValidationSchema() => CatalogValidationSchema.Create(Definition, legacy: true);

    /// <summary>Derives a catalogue containing the selected components and retaining the source version.</summary>
    /// <param name="catalogId">The new catalogue ID.</param>
    /// <param name="components">The source component names to retain.</param>
    /// <param name="catalog">The owned derived catalogue on success.</param>
    /// <param name="diagnostic">The reason derivation failed, if any.</param>
    /// <returns>Whether the derived catalogue was created.</returns>
    public bool TryDerive(string catalogId, IEnumerable<string> components, out LegacyCatalog? catalog, out A2uiDiagnostic? diagnostic)
    {
        ArgumentNullException.ThrowIfNull(components);
        catalog = null;
        var document = JsonNode.Parse(Definition.GetRawText())!.AsObject();
        foreach (var key in new[] { "$id", "title", "description", "instructions" })
            document.Remove(key);
        if (!CatalogRegistry.SelectEntries(document, "components", components.Select(CatalogEntry.Keep), out diagnostic))
            return false;
        return TryLoad(Encoding.UTF8.GetBytes(document.ToJsonString()), catalogId, out catalog, out diagnostic);
    }

    private static IEnumerable<JsonObject> References(JsonNode? node)
    {
        if (node is JsonObject map)
        {
            if (map["$ref"]?.GetValueKind() == JsonValueKind.String)
                yield return map;
            foreach (var (_, child) in map)
                foreach (var reference in References(child))
                    yield return reference;
        }
        else if (node is JsonArray list)
            foreach (var child in list)
                foreach (var reference in References(child))
                    yield return reference;
    }

    private static class BuiltIn
    {
        internal static readonly LegacyCatalog V09 = new(ProtocolSchemas.Read("V091.basic_v09.json"));
    }
}
