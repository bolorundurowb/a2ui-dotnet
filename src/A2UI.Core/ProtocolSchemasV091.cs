using System.Text.Json;
using System.Text.Json.Nodes;

namespace A2UI.Core;

public static partial class ProtocolSchemas
{
    /// <summary>The immutable common types schema shared by A2UI 0.9 and 0.9.1.</summary>
    public static JsonElement CommonTypesV091 => LegacyCommonTypes.Schema;

    /// <summary>Reads a standalone A2UI 0.9 or 0.9.1 common type before catalogue resolution.</summary>
    /// <param name="definition">The common type name as written in the protocol schema.</param>
    /// <param name="value">The JSON value to validate.</param>
    /// <param name="validated">The owned JSON value on success.</param>
    /// <returns>A diagnostic if the value is invalid, or null if it is valid.</returns>
    public static A2uiDiagnostic? ReadCommonTypeV091(string definition, JsonElement value, out JsonElement validated)
    {
        validated = default;
        ArgumentNullException.ThrowIfNull(definition);
        if (!LegacyCommonTypes.Standalone.GetProperty("$defs").TryGetProperty(definition, out var schema))
            return new("ValidationError", "", $"Unknown common type '{definition}'.");
        if (value.ValueKind == JsonValueKind.Undefined)
            return new("ValidationError", "", "Expected a JSON value.");
        if (LegacyCommonTypes.Validator.Validate(value, schema, LegacyCommonTypes.Standalone) is { } error)
            return error with { Code = "ValidationError" };
        validated = value.Clone();
        return null;
    }

    internal static JsonElement ClientCapabilitiesV091 => LegacyCapabilities.Schema;

    private static class LegacyCapabilities
    {
        internal static readonly JsonElement Schema = Read("V091.client_capabilities.json");
    }

    private static class LegacyCommonTypes
    {
        internal static readonly JsonElement Schema = Read("V091.common_types.json");
        internal static readonly JsonElement Standalone = CreateStandaloneSchema();
        internal static readonly SchemaValidator Validator = new(Resolve);

        private static JsonElement CreateStandaloneSchema()
        {
            var document = JsonNode.Parse(Schema.GetRawText())!.AsObject();
            var call = document["$defs"]!["FunctionCall"]!.AsObject();
            // A standalone call checks its common fields. Wire validation resolves the
            // catalogue's function signature using the original schema.
            call.Remove("oneOf");
            call["additionalProperties"] = false;
            return Parse(document.ToJsonString());
        }
    }
}
