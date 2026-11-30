using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

// The wire delta contains the cumulative component list. Validation only needs
// the appended definitions while the earlier definitions and mirror are intact.
internal sealed class ComponentStreamPreview(int offset, string surfaceId)
{
    private const string Suffix = "]}}";
    // The enclosing block array, envelope and operation consume three of the
    // JSON reader's 64 container levels before the components array starts.
    private static readonly JsonReaderState ArrayReader = new(new JsonReaderOptions
    {
        AllowTrailingCommas = true,
        MaxDepth = 61
    });
    private readonly string _prefix = "{\"version\":\"1.0\",\"updateComponents\":{\"surfaceId\":"
        + "\"" + JsonEncodedText.Encode(surfaceId) + "\",\"components\":[";
    private readonly HashSet<string> _componentIds = new(StringComparer.Ordinal);
    private ImmutableList<string> _components = [];
    private int _offset = offset;
    private int _componentBytes;
    private long _revision = -1;

    internal IReadOnlyList<WireMessage>? Published { get; private set; }

    internal static ComponentStreamPreview? TryStart(string raw, int offset)
    {
        var bytes = Encoding.UTF8.GetBytes(raw);
        var reader = new Utf8JsonReader(bytes, false, default);
        try
        {
            if (!Read(ref reader, JsonTokenType.StartArray) || !Read(ref reader, JsonTokenType.StartObject) ||
                !Property(ref reader, "version"u8) || !Read(ref reader, JsonTokenType.String) ||
                !reader.ValueTextEquals(WireMessage.Version) || !Property(ref reader, "updateComponents"u8) ||
                !Read(ref reader, JsonTokenType.StartObject) || !Property(ref reader, "surfaceId"u8) ||
                !Read(ref reader, JsonTokenType.String))
                return null;
            var id = reader.GetString()!;
            if (!Property(ref reader, "components"u8) || !Read(ref reader, JsonTokenType.StartArray))
                return null;
            return new(offset + Encoding.UTF8.GetCharCount(bytes.AsSpan(0, (int)reader.BytesConsumed)),
                id);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return null;
        }

        static bool Read(ref Utf8JsonReader reader, JsonTokenType type) => reader.Read() && reader.TokenType == type;
        static bool Property(ref Utf8JsonReader reader, ReadOnlySpan<byte> name) =>
            Read(ref reader, JsonTokenType.PropertyName) && reader.ValueTextEquals(name);
    }

    internal bool Advance(StringBuilder body, RendererState state, HashSet<string> surfaces)
    {
        if (_revision >= 0 && _revision != state.Revision)
            return false;

        var remaining = body.ToString(_offset, body.Length - _offset).TrimStart(' ', '\t', '\r', '\n');
        if (remaining.Length == 0) return true;
        var first = _components.Count == 0;
        if (!first)
        {
            if (!remaining.StartsWith(',')) return false;
            remaining = remaining[1..];
        }
        var bytes = Encoding.UTF8.GetBytes("[" + remaining);
        var reader = new Utf8JsonReader(bytes, false, ArrayReader);
        var start = -1;
        var end = 0;
        try
        {
            while (reader.Read())
            {
                if (reader.CurrentDepth == 0 && reader.TokenType == JsonTokenType.EndArray)
                    return false;
                if (reader.CurrentDepth != 1) continue;
                if (reader.TokenType == JsonTokenType.StartObject)
                    start = start < 0 ? (int)reader.TokenStartIndex : start;
                else if (reader.TokenType == JsonTokenType.EndObject)
                    end = (int)reader.BytesConsumed;
                else
                    return false;
            }
        }
        catch (JsonException)
        {
            return false;
        }
        if (end == 0) return true;
        var added = Encoding.UTF8.GetString(bytes.AsSpan(start, end - start));
        if (DirectJson.Decode(_prefix + added + Suffix, out var delta) is not null)
            return false;

        var items = delta[0].Payload.GetProperty("components");
        var nextBytes = _componentBytes;
        var text = new List<string>();
        foreach (var item in items.EnumerateArray())
        {
            if (_componentIds.Contains(item.GetProperty("id").GetString()!))
                return false;
            var component = item.GetRawText();
            nextBytes += Encoding.UTF8.GetByteCount(component) + 1;
            text.Add(component);
        }
        if ((long)nextBytes + _prefix.Length + Suffix.Length - 1 > WireMessage.DefaultMaxEncodedBytes)
            return false;

        if (state.Prepare(delta, out var turn, surfaces, false, default) is not null)
            return false;
        using (turn)
        {
            turn!.Commit();
            turn.Acknowledge(delta[0]);
        }
        surfaces.Add(surfaceId);
        _revision = state.Revision;
        var consumed = Encoding.UTF8.GetCharCount(bytes.AsSpan(1, end - 1));
        _offset = body.Length - remaining.Length + consumed;
        foreach (var item in items.EnumerateArray())
            _componentIds.Add(item.GetProperty("id").GetString()!);
        _componentBytes = nextBytes;
        _components = _components.AddRange(text);
        Published = new CumulativeArrayMessage("updateComponents", _prefix, _components);
        return true;
    }
}
