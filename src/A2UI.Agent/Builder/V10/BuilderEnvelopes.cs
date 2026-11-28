using System.Text.Json.Nodes;
using A2UI.Core;

namespace A2UI.Agent.Builder.V10;

/// <summary>
/// Packages flattened component lists into A2UI v1.0 wire envelopes.
/// </summary>
public static class BuilderEnvelopes
{
    /// <summary>
    /// Builds the wire envelope list for a builder conformance case.
    /// </summary>
    /// <param name="surfaceId">The target surface identifier.</param>
    /// <param name="components">Flattened component dictionaries.</param>
    /// <param name="catalogId">An optional catalog identifier that triggers a create-surface envelope.</param>
    /// <param name="dataModel">Optional data-model updates to append.</param>
    /// <returns>The envelope objects in wire order.</returns>
    public static List<JsonObject> Build(
        string surfaceId,
        IReadOnlyList<JsonObject> components,
        string? catalogId = null,
        IReadOnlyDictionary<string, object?>? dataModel = null)
    {
        var messages = new List<JsonObject>();
        if (catalogId is not null)
        {
            messages.Add(new JsonObject
            {
                ["version"] = WireMessage.Version,
                ["createSurface"] = new JsonObject
                {
                    ["surfaceId"] = surfaceId,
                    ["catalogId"] = catalogId
                }
            });
        }

        messages.Add(new JsonObject
        {
            ["version"] = WireMessage.Version,
            ["updateComponents"] = new JsonObject
            {
                ["surfaceId"] = surfaceId,
                ["components"] = new JsonArray(components.Select(component => component.DeepClone()).ToArray())
            }
        });

        if (dataModel is not null)
        {
            foreach (var (path, value) in dataModel)
            {
                messages.Add(new JsonObject
                {
                    ["version"] = WireMessage.Version,
                    ["updateDataModel"] = new JsonObject
                    {
                        ["surfaceId"] = surfaceId,
                        ["path"] = path,
                        ["value"] = WireJson.Value(value)
                    }
                });
            }
        }

        return messages;
    }
}