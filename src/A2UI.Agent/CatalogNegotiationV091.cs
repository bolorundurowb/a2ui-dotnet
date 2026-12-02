using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Core;

namespace A2UI.Agent;

public static partial class CatalogNegotiation
{
    /// <summary>Reads legacy client capabilities shared by A2UI v0.9 and v0.9.1.</summary>
    /// <param name="metadata">The host metadata object, which may be null or undefined.</param>
    /// <param name="capabilities">The owned version-keyed capabilities, or an undefined element when absent.</param>
    /// <param name="diagnostic">The validation diagnostic, if any.</param>
    /// <returns>Whether metadata was read successfully.</returns>
    public static bool TryReadV091Capabilities(JsonElement metadata, out JsonElement capabilities, out A2uiDiagnostic? diagnostic)
    {
        const string key = "a2uiClientCapabilities";
        capabilities = default;
        diagnostic = null;
        if (metadata.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return true;
        if (metadata.ValueKind != JsonValueKind.Object)
        {
            diagnostic = new("CatalogError", "", "Expected a request metadata object.");
            return false;
        }
        if (!metadata.TryGetProperty(key, out var value) || value.ValueKind == JsonValueKind.Null)
            return true;
        if (DirectJson.V091Schemas.Validate(value, DirectJson.V091Schemas.ClientCapabilities) is { } error)
        {
            diagnostic = new("CatalogError", "/" + key + error.Path, error.Message);
            return false;
        }

        // Both legacy wire spellings use the same metadata key. Ignore entries
        // for unrelated protocol versions in the same capabilities object.
        using var selected = JsonDocument.Parse("{\"v0.9\":" + value.GetProperty("v0.9").GetRawText() + "}");
        capabilities = selected.RootElement.Clone();
        return true;
    }

    /// <summary>Selects a legacy base catalog and optionally merges client-provided definitions.</summary>
    /// <param name="registered">The available legacy catalog documents, in registration order.</param>
    /// <param name="capabilities">The unwrapped legacy capabilities entry. Null and undefined select the default catalog.</param>
    /// <param name="acceptInlineCatalogs">Whether the client may extend the selected catalog.</param>
    /// <param name="catalog">The owned selected catalog on success.</param>
    /// <param name="diagnostic">The selection diagnostic, if any.</param>
    /// <returns>Whether a catalog was selected.</returns>
    public static bool TrySelectV091Catalog(IReadOnlyList<JsonElement> registered, JsonElement capabilities,
        bool acceptInlineCatalogs, out JsonElement catalog, out A2uiDiagnostic? diagnostic)
    {
        ArgumentNullException.ThrowIfNull(registered);
        catalog = default;
        diagnostic = null;
        var candidates = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var candidate in registered)
        {
            if (candidate.ValueKind != JsonValueKind.Object || !candidate.TryGetProperty("catalogId", out var id) ||
                id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
            {
                diagnostic = new("CatalogError", "/catalogId", "A registered catalog must have an identifier.");
                return false;
            }
            candidates.TryAdd(id.GetString()!, candidate);
        }
        if (registered.Count == 0)
        {
            diagnostic = new("CatalogError", "", "No catalogs are registered.");
            return false;
        }

        if (capabilities.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            catalog = registered[0].Clone();
            return true;
        }
        if (capabilities.ValueKind != JsonValueKind.Object)
        {
            diagnostic = new("CatalogError", "", "Expected a legacy client capabilities entry.");
            return false;
        }

        var hasIds = capabilities.TryGetProperty("supportedCatalogIds", out var ids);
        var hasInline = capabilities.TryGetProperty("inlineCatalogs", out var inline);
        if (hasIds && (ids.ValueKind != JsonValueKind.Array || ids.EnumerateArray().Any(id => id.ValueKind != JsonValueKind.String)) ||
            hasInline && inline.ValueKind != JsonValueKind.Array)
        {
            diagnostic = new("CatalogError", "", "Expected catalog IDs and inline catalogs to be arrays.");
            return false;
        }
        var hasExtensions = hasInline && inline.GetArrayLength() > 0;
        if (hasExtensions && !acceptInlineCatalogs)
        {
            diagnostic = new("CatalogError", "/inlineCatalogs", "The client supplied inline catalogs but the agent does not accept inline catalogs.");
            return false;
        }

        JsonElement selected = default;
        if (hasIds)
            foreach (var id in ids.EnumerateArray())
                if (candidates.TryGetValue(id.GetString()!, out selected))
                    break;
        if (selected.ValueKind == JsonValueKind.Undefined)
        {
            if (hasIds && ids.GetArrayLength() != 0 && !hasExtensions)
            {
                diagnostic = new("CatalogError", "/supportedCatalogIds", "No client-supported catalog found on the agent side.");
                return false;
            }
            selected = registered[0];
        }
        if (!hasExtensions)
        {
            catalog = selected.Clone();
            return true;
        }

        using var metadata = JsonDocument.Parse("{\"v0.9\":{\"supportedCatalogIds\":[],\"inlineCatalogs\":" +
            inline.GetRawText() + "}}");
        if (DirectJson.V091Schemas.Validate(metadata.RootElement, DirectJson.V091Schemas.ClientCapabilities) is { } error)
        {
            diagnostic = new("CatalogError", error.Path, error.Message);
            return false;
        }
        var merged = JsonNode.Parse(selected.GetRawText())!.AsObject();
        foreach (var entry in inline.EnumerateArray())
        {
            foreach (var field in new[] { "components", "theme" })
            {
                if (!entry.TryGetProperty(field, out var additions))
                    continue;
                if (merged[field] is not JsonObject existing)
                {
                    existing = new JsonObject();
                    merged[field] = existing;
                }
                foreach (var addition in additions.EnumerateObject())
                    existing[addition.Name] = JsonNode.Parse(addition.Value.GetRawText());
            }
            if (entry.TryGetProperty("functions", out var functions))
            {
                if (merged["functions"] is not JsonArray existing)
                {
                    diagnostic = new("CatalogError", "/functions", "Inline functions require an array-shaped base catalog function list.");
                    return false;
                }
                foreach (var function in functions.EnumerateArray())
                    existing.Add(JsonNode.Parse(function.GetRawText()));
            }
        }
        using var mergedDocument = JsonDocument.Parse(merged.ToJsonString());
        catalog = mergedDocument.RootElement.Clone();
        return true;
    }
}
