using System.Text.Json.Nodes;

namespace A2UI.Agent.Builder.V091;

/// <summary>Packages shared builder nodes into A2UI 0.9 or 0.9.1 wire envelopes.</summary>
public static class BuilderEnvelopes
{
    /// <summary>Builds ordered legacy envelopes from the flattened builder components.</summary>
    /// <param name="surfaceId">The target surface ID.</param>
    /// <param name="components">Components from the shared component flattener.</param>
    /// <param name="catalogId">A catalogue ID to emit a create-surface envelope, or null for an existing surface.</param>
    /// <param name="dataModel">Optional data-model updates keyed by pointer.</param>
    /// <param name="version">The wire spelling to emit.</param>
    /// <returns>Owned envelope objects in wire order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The wire spelling is unsupported.</exception>
    public static List<JsonObject> Build(string surfaceId, IReadOnlyList<JsonObject> components,
        string? catalogId = null, IReadOnlyDictionary<string, object?>? dataModel = null, string version = "v0.9")
    {
        if (version is not ("v0.9" or "v0.9.1"))
            throw new ArgumentOutOfRangeException(nameof(version));

        var messages = V10.BuilderEnvelopes.Build(surfaceId, components, catalogId, dataModel);
        foreach (var message in messages)
        {
            message["version"] = version;
            if (message["updateComponents"]?["components"] is JsonArray list)
                foreach (var component in list)
                    ConvertComponent(component!.AsObject());
        }
        return messages;
    }

    private static void ConvertComponent(JsonObject component)
    {
        Rename(component, "@accessibility", "accessibility");
        Rename(component, "@checks", "checks");
        foreach (var member in component)
            ConvertBindingOrCall(member.Value);
    }

    private static void ConvertBindingOrCall(JsonNode? node)
    {
        if (node is JsonObject value)
        {
            if (value["@path"]?.GetValueKind() == System.Text.Json.JsonValueKind.String)
                Rename(value, "@path", "path");
            if (value["@call"]?.GetValueKind() == System.Text.Json.JsonValueKind.String)
                Rename(value, "@call", "call");
            foreach (var member in value)
                ConvertBindingOrCall(member.Value);
        }
        else if (node is JsonArray list)
            foreach (var child in list)
                ConvertBindingOrCall(child);
    }

    private static void Rename(JsonObject value, string current, string legacy)
    {
        if (!value.TryGetPropertyValue(current, out var member))
            return;
        if (value.ContainsKey(legacy))
            throw new InvalidOperationException($"The component declares both '{current}' and '{legacy}'.");
        value.Remove(current);
        value[legacy] = member;
    }
}
