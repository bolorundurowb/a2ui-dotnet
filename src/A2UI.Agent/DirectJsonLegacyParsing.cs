using System.Buffers;
using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

public static partial class DirectJson
{
    /// <summary>Reads ordered text and JSON blocks from a legacy Direct JSON response.</summary>
    /// <param name="response">A complete response containing at least one framed JSON block.</param>
    /// <param name="parts">The text and schema-independent JSON arrays in response order.</param>
    /// <returns>A parse diagnostic on failure, or null on success.</returns>
    public static A2uiDiagnostic? ParseV091Response(string response,
        out IReadOnlyList<(string Text, JsonElement? Payload)> parts)
    {
        parts = Array.Empty<(string, JsonElement?)>();
        var parsed = new List<(string, JsonElement?)>();
        var text = "";
        var hasPayload = false;
        foreach (var part in Unwrap(response))
        {
            if (!part.IsPayload)
            {
                text = part.Content;
                continue;
            }
            if (!part.IsFinal)
                return new("ParseError", "", "Closing A2UI JSON tag not found in response.");
            if (ParseV091Payload(part.Content, out var payload) is { } error)
                return error;
            parsed.Add((text, payload));
            text = "";
            hasPayload = true;
        }

        if (!hasPayload)
            return new("ParseError", "", "A2UI JSON block not found in response.");
        if (text.Length != 0)
            parsed.Add((text, null));
        parts = parsed.AsReadOnly();
        return null;
    }

    /// <summary>Reads and normalises a legacy Direct JSON payload before wire validation.</summary>
    /// <param name="raw">A JSON object or array, optionally fenced.</param>
    /// <param name="payload">The owned JSON array on success.</param>
    /// <returns>A parse diagnostic on failure, or null on success.</returns>
    public static A2uiDiagnostic? ParseV091Payload(string raw, out JsonElement payload) =>
        ParseV091Payload(raw, out payload, normaliseApostrophes: true);

    internal static A2uiDiagnostic? ParseV091Payload(string raw, out JsonElement payload, bool normaliseApostrophes)
    {
        ArgumentNullException.ThrowIfNull(raw);
        payload = default;
        var cleaned = Clean(raw);
        if (cleaned.Length == 0)
            return new("ParseError", "", "A2UI JSON part is empty.");
        try
        {
            using var document = ReadBlock(normaliseApostrophes ? cleaned.Replace('’', (char)39) : cleaned);
            var root = document.RootElement;
            if (root.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
                return new("ParseError", "", "Failed to parse an A2UI JSON object or array.");
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                var wrap = root.ValueKind == JsonValueKind.Object;
                if (wrap) writer.WriteStartArray();
                root.WriteTo(writer);
                if (wrap) writer.WriteEndArray();
            }
            using var normalised = JsonDocument.Parse(buffer.WrittenMemory);
            payload = normalised.RootElement.Clone();
            return null;
        }
        catch (JsonException exception)
        {
            var hint = exception.Message.Contains("escap", StringComparison.OrdinalIgnoreCase)
                ? " Unescaped backslash found in a JSON string."
                : "";
            return new("ParseError", "", "Failed to parse A2UI JSON." + hint);
        }
    }
}
