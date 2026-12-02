using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace A2UI.Core;

public static partial class ProtocolSchemas
{
    /// <summary>Returns the agent-to-renderer wire schema for A2UI 0.9 or 0.9.1.</summary>
    /// <param name="version">The specification version, <c>v0.9</c> or <c>v0.9.1</c>.</param>
    /// <returns>The immutable wire schema for that version.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The version is unsupported.</exception>
    public static JsonElement GetLegacyAgentToRendererSchema(string version) => version switch
    {
        "v0.9" => LegacyAgentToRenderer.V09,
        "v0.9.1" => LegacyAgentToRenderer.V091,
        _ => throw new ArgumentOutOfRangeException(nameof(version))
    };

    private static class LegacyAgentToRenderer
    {
        internal static readonly JsonElement V091 = Read("V091.server_to_client.json");
        internal static readonly JsonElement V09 = CreateV09Schema();

        private static JsonElement CreateV09Schema()
        {
            // The pinned 0.9 schema uses a constant where 0.9.1 accepts both wire spellings.
            var schema = JsonNode.Parse(V091.GetRawText())!.AsObject();
            foreach (var (_, message) in schema["$defs"]!.AsObject())
                message!["properties"]!["version"] = new JsonObject { ["const"] = "v0.9" };
            return Parse(schema.ToJsonString());
        }
    }
}

/// <summary>Reads A2UI 0.9 and 0.9.1 wire messages independently of the selected catalogue.</summary>
public static class LegacyWire
{
    private static readonly SchemaValidator Validator = new(_ => null, deferCatalogItems: true);
    private static readonly string[] Kinds = ["createSurface", "updateComponents", "updateDataModel", "deleteSurface"];

    /// <summary>Decodes one legacy agent message. Component and theme checks require a surface catalogue.</summary>
    /// <param name="utf8">The complete UTF-8 wire message.</param>
    /// <param name="message">The owned JSON envelope on success.</param>
    /// <returns>A diagnostic if the envelope is invalid.</returns>
    public static A2uiDiagnostic? ReadAgentMessage(ReadOnlyMemory<byte> utf8, out JsonElement message)
    {
        message = default;
        if (!WireJson.TryReadMessage(utf8, WireMessage.DefaultMaxEncodedBytes, out var envelope, out var error))
            return error;
        if (envelope.ValueKind != JsonValueKind.Object ||
            !envelope.TryGetProperty("version", out var version) ||
            version.ValueKind != JsonValueKind.String || version.GetString() is not ("v0.9" or "v0.9.1"))
            return new("ValidationError", "/version", "Expected A2UI version v0.9 or v0.9.1.");

        var spelling = version.GetString()!;
        string? kind = null;
        foreach (var property in envelope.EnumerateObject())
        {
            if (property.NameEquals("version"))
                continue;
            if (!Kinds.Contains(property.Name, StringComparer.Ordinal))
                return new("ValidationError", WireJson.Path("", property.Name),
                    $"Message action '{property.Name}' is not supported in protocol version {spelling}.");
            if (kind is not null)
                return new("ValidationError", "", "Message contains multiple conflicting update actions.");
            kind = property.Name;
        }
        if (kind is null)
            return new("ValidationError", "", "Expected one message action.");

        var body = envelope.GetProperty(kind);
        if (body.ValueKind == JsonValueKind.Object &&
            (!body.TryGetProperty("surfaceId", out var surfaceId) || surfaceId.ValueKind != JsonValueKind.String))
            return new("ValidationError", WireJson.Path("/" + kind, "surfaceId"), "surfaceId must be a string.");

        var document = ProtocolSchemas.GetLegacyAgentToRendererSchema(spelling);
        var definition = char.ToUpperInvariant(kind[0]) + kind[1..] + "Message";
        if (Validator.Validate(envelope, document.GetProperty("$defs").GetProperty(definition), document) is { } diagnostic)
            return new("ValidationError", diagnostic.Path, diagnostic.Code == "missingProperty"
                ? $"Missing required property at '{diagnostic.Path}'."
                : $"Invalid message field at '{diagnostic.Path}'. {diagnostic.Message}");

        if (kind == "updateComponents")
        {
            var index = 0;
            foreach (var component in body.GetProperty("components").EnumerateArray())
            {
                var componentPath = "/updateComponents/components/" + index++.ToString(CultureInfo.InvariantCulture);
                if (component.ValueKind != JsonValueKind.Object || !component.TryGetProperty("id", out var id))
                    return new("ValidationError", componentPath, "Component is missing an 'id'.");
                if (id.ValueKind != JsonValueKind.String)
                    return new("ValidationError", componentPath + "/id", "Component id must be a string.");
            }
        }

        if (kind == "updateDataModel" && body.TryGetProperty("path", out var path) &&
            !DataPointer.TryParse(path.GetString()!, dropEmptySegments: true, out _))
            return new("ValidationError", "/updateDataModel/path", "Invalid path syntax.");

        message = envelope;
        return null;
    }
}
