using System.Buffers;
using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

public static partial class DirectJson
{
    /// <summary>Compiles an A2UI 0.9.1 Direct JSON batch for the pinned Basic Catalog.</summary>
    /// <param name="raw">One unwrapped envelope or an ordered JSON array of envelopes.</param>
    /// <param name="messages">Owned, validated envelopes in input order. Each envelope retains its version spelling.</param>
    /// <returns>A diagnostic on failure, or null on success.</returns>
    /// <remarks>
    /// Accepts the <c>v0.9</c> and <c>v0.9.1</c> wire spellings. Validation covers the envelopes and
    /// the Basic Catalogue identifier on surface creation. Use <see cref="LegacySurfaceState"/>
    /// for stateful validation against a loaded catalogue.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="raw"/> is null.</exception>
    public static A2uiDiagnostic? CompileV091(string raw, out IReadOnlyList<JsonElement> messages)
    {
        ArgumentNullException.ThrowIfNull(raw);
        messages = Array.Empty<JsonElement>();
        try
        {
            using var document = ReadBlock(Clean(raw));
            var root = document.RootElement;
            var entries = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToArray() : [root];
            var validated = new List<JsonElement>(entries.Length);
            var buffer = new ArrayBufferWriter<byte>();
            foreach (var entry in entries)
            {
                buffer.Clear();
                using (var writer = new Utf8JsonWriter(buffer))
                    entry.WriteTo(writer);
                if (LegacyWire.ReadAgentMessage(buffer.WrittenMemory, out var envelope) is { } diagnostic)
                    return diagnostic;
                if (V091Schemas.Validate(envelope, V091Schemas.ServerToClient) is { } error)
                    return error;
                if (envelope.TryGetProperty("createSurface", out var create) &&
                    create.GetProperty("catalogId").GetString() != V091Schemas.CatalogId)
                    return Invalid("createSurface/catalogId", "Expected the A2UI 0.9.1 Basic Catalog.");
                validated.Add(envelope);
            }
            messages = validated.AsReadOnly();
            return null;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or ArgumentException)
        {
            return new("ParseError", "", "Expected a Direct JSON message block.");
        }
    }

    /// <summary>Reads a renderer action or error in the A2UI 0.9.1 wire format.</summary>
    /// <param name="utf8">The complete UTF-8 renderer message.</param>
    /// <param name="message">The owned renderer envelope on success.</param>
    /// <returns>A diagnostic on failure, or null on success.</returns>
    public static A2uiDiagnostic? ParseV091RendererMessage(ReadOnlyMemory<byte> utf8, out JsonElement message)
    {
        message = default;
        if (!WireJson.TryReadMessage(utf8, WireMessage.DefaultMaxEncodedBytes, out var envelope, out var diagnostic))
            return diagnostic;
        if (V091Schemas.Validate(envelope, V091Schemas.ClientToServer) is { } error)
            return error;
        message = envelope;
        return null;
    }

    internal static class V091Schemas
    {
        private const string BaseUri = "https://a2ui.org/specification/v0_9/";
        internal static readonly JsonElement ServerToClient = ProtocolSchemas.GetLegacyAgentToRendererSchema("v0.9.1");
        internal static readonly JsonElement ClientToServer = Load("client_to_server.json");
        internal static readonly JsonElement ClientCapabilities = ProtocolSchemas.ClientCapabilitiesV091;
        private static readonly JsonElement Common = ProtocolSchemas.CommonTypesV091;
        private static readonly JsonElement Catalog = Load("catalog.json");
        internal static readonly string CatalogId = Catalog.GetProperty("catalogId").GetString()!;
        private static readonly SchemaValidator Validator = new(reference => reference switch
        {
            "common_types.json" or BaseUri + "common_types.json" => Common,
            "catalog.json" => Catalog,
            "https://json-schema.org/draft/2020-12/schema" => ProtocolSchemas.Resolve(reference),
            _ => null
        });

        internal static A2uiDiagnostic? Validate(JsonElement message, JsonElement schema) =>
            Validator.Validate(message, schema, schema);

        private static JsonElement Load(string file)
        {
            using var stream = typeof(DirectJson).Assembly.GetManifestResourceStream("A2UI.Agent.Upstream.V091." + file)
                ?? throw new InvalidOperationException("Missing pinned A2UI 0.9.1 asset " + file);
            using var document = JsonDocument.Parse(stream);
            return document.RootElement.Clone();
        }
    }
}
