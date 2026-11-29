using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>Catalog list checks shared by Express prompts and processors.</summary>
public static class CatalogInference
{
    internal static bool IsAtLeastV10(JsonElement catalog) =>
        catalog.TryGetProperty("protocolVersion", out var version) &&
        (version.ValueEquals("1.0") || version.ValueEquals("1.0.0"));

    internal static A2uiDiagnostic? CheckMixedCatalogs(CatalogRegistry catalogs)
    {
        if (catalogs.CatalogIds.Count == 0)
            return new A2uiDiagnostic("CatalogError", "", "At least one active catalog is required.");
        if (catalogs.CatalogIds.Count > 1)
        {
            catalogs.TryGetDefinition(catalogs.CatalogIds.First(), out var first);
            if (!IsAtLeastV10(first))
                return new A2uiDiagnostic("CatalogError", "", "Several catalogs need A2UI v1.0 or later, but the catalogs target v0.9.");
        }

        return null;
    }

    /// <summary>Returns renderer functions the agent may invoke without user activation.</summary>
    public static IReadOnlyList<string> AgentCallableFunctions(CatalogRegistry catalogs)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in catalogs.CatalogIds)
        {
            if (!catalogs.TryGetDefinition(id, out var definition) || !IsAtLeastV10(definition))
                continue;
            if (!definition.TryGetProperty("functions", out var functions) || functions.ValueKind != JsonValueKind.Object)
                continue;
            foreach (var function in functions.EnumerateObject())
            {
                var name = function.Name;
                if (!seen.Add(name))
                    continue;
                var schema = function.Value;
                var callers = schema.TryGetProperty("allowedCallers", out var allowed)
                    ? allowed.GetString() : "rendererOnly";
                var activation = schema.TryGetProperty("requiresUserActivation", out var flag) && flag.GetBoolean();
                if (!activation && callers is "agentOnly" or "rendererOrAgent")
                    names.Add(name);
            }
        }

        return names;
    }
}