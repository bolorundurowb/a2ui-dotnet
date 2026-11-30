using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

internal sealed class DataStreamPreview(int offset, string prefix, string surfaceId, int pathDepth)
{
    private static readonly JsonReaderState ArrayReader = new(new JsonReaderOptions
    {
        AllowTrailingCommas = true,
        MaxDepth = 61
    });
    private ImmutableList<string> _entries = [];
    private ImmutableList<string> _lastPublished = [];
    private int _offset = offset;
    private int _entryBytes;
    private int _initialBytes;
    private long _retainedByteHeadroom;
    private long _revision = -1;

    internal IReadOnlyList<WireMessage>? Published { get; private set; }

    internal static DataStreamPreview? TryStart(string raw, int offset)
    {
        var bytes = Encoding.UTF8.GetBytes(raw);
        var reader = new Utf8JsonReader(bytes, false, default);
        try
        {
            if (!Read(ref reader, JsonTokenType.StartArray) || !Read(ref reader, JsonTokenType.StartObject) ||
                !Property(ref reader, "version"u8) || !Read(ref reader, JsonTokenType.String) ||
                !reader.ValueTextEquals(WireMessage.Version) || !Property(ref reader, "updateDataModel"u8) ||
                !Read(ref reader, JsonTokenType.StartObject) || !Property(ref reader, "surfaceId"u8) ||
                !Read(ref reader, JsonTokenType.String))
                return null;
            var id = reader.GetString()!;
            var header = "{\"version\":\"1.0\",\"updateDataModel\":{\"surfaceId\":\"" + JsonEncodedText.Encode(id) + "\"";
            if (!Read(ref reader, JsonTokenType.PropertyName))
                return null;
            var depth = 0;
            if (reader.ValueTextEquals("path"u8))
            {
                if (!Read(ref reader, JsonTokenType.String) ||
                    !DataPointer.TryParse(reader.GetString()!, out var segments))
                    return null;
                depth = segments.Length;
                header += ",\"path\":\"" + JsonEncodedText.Encode(reader.GetString()!) + "\"";
                if (!Read(ref reader, JsonTokenType.PropertyName))
                    return null;
            }
            if (!reader.ValueTextEquals("value"u8) || !Read(ref reader, JsonTokenType.StartArray))
                return null;
            return new(offset + Encoding.UTF8.GetCharCount(bytes.AsSpan(0, (int)reader.BytesConsumed)),
                header + ",\"value\":[", id, depth);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return null;
        }

        static bool Read(ref Utf8JsonReader reader, JsonTokenType type) => reader.Read() && reader.TokenType == type;
        static bool Property(ref Utf8JsonReader reader, ReadOnlySpan<byte> name) =>
            Read(ref reader, JsonTokenType.PropertyName) && reader.ValueTextEquals(name);
    }

    internal bool Advance(StringBuilder body, RendererState state, HashSet<string> surfaces, Func<string, WireMessage?> preview)
    {
        if (_revision >= 0 && _revision != state.Revision)
            return false;

        var remaining = body.ToString(_offset, body.Length - _offset).TrimStart(' ', '\t', '\r', '\n');
        if (_entries.Count != 0)
        {
            if (remaining.Length == 0) return true;
            if (!remaining.StartsWith(',')) return false;
            remaining = remaining[1..];
        }
        var bytes = Encoding.UTF8.GetBytes("[" + remaining);
        var reader = new Utf8JsonReader(bytes, false, ArrayReader);
        var count = 0;
        var end = 0;
        try
        {
            while (reader.Read())
            {
                if (reader.CurrentDepth == 0 && reader.TokenType == JsonTokenType.EndArray)
                    return false;
                if (reader.CurrentDepth != 1 || reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                    continue;
                count++;
                end = (int)reader.BytesConsumed;
            }
        }
        catch (JsonException)
        {
            return false;
        }
        var message = preview("[" + prefix + remaining);
        if (message is null)
            return true;
        var value = message.Payload.GetProperty("value");
        if (WireJson.ExceedsContainerDepth(value, pathDepth) || value.GetArrayLength() < count)
            return false;
        var text = new List<string>();
        var length = _entryBytes;
        foreach (var entry in value.EnumerateArray())
        {
            var item = entry.GetRawText();
            length += Encoding.UTF8.GetByteCount(item) + 1;
            text.Add(item);
        }
        if ((long)length + prefix.Length + 2 > WireMessage.DefaultMaxEncodedBytes)
            return false;
        if (_revision < 0)
        {
            if (state.Prepare([message], out var turn, null, false, default) is not null)
                return false;
            using (turn)
            {
                _initialBytes = length;
                _retainedByteHeadroom = turn!.RetainedByteHeadroom;
            }
        }
        // Materialising a nested update can escape characters when it serialises
        // the model. Reserve the worst-case growth until full validation resumes.
        if (6L * (length - _initialBytes) > _retainedByteHeadroom)
            return false;

        var snapshot = _entries.AddRange(text);
        if (Published is null || _lastPublished.Count != snapshot.Count ||
            !text.SequenceEqual(_lastPublished.Skip(_entries.Count)))
        {
            Published = new CumulativeArrayMessage("updateDataModel", prefix, snapshot);
            _lastPublished = snapshot;
            state.CommitDataPreview(Published);
            _revision = state.Revision;
            surfaces.Add(surfaceId);
        }
        if (end != 0)
        {
            var consumed = Encoding.UTF8.GetCharCount(bytes.AsSpan(1, end - 1));
            _offset = body.Length - remaining.Length + consumed;
            for (var i = 0; i < count; i++)
                _entryBytes += Encoding.UTF8.GetByteCount(text[i]) + 1;
            _entries = _entries.AddRange(text.Take(count));
        }
        return true;
    }
}
