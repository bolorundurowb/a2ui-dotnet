using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

public sealed partial class DirectJsonStream
{
    // The completed prefix never changes. Only the current component is parsed and revalidated while it grows.
    private sealed class LegacyComponentPreview(int offset, string prefix, string surfaceId)
    {
        private const string Suffix = "]}}";
        private static readonly JsonReaderState ArrayReader = new(new JsonReaderOptions { AllowTrailingCommas = true, MaxDepth = 61 });
        private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
        private ImmutableList<string> _complete = [];
        private int _offset = offset;
        private string? _partial;

        internal IReadOnlyList<WireMessage>? Published { get; private set; }

        internal static LegacyComponentPreview? TryStart(string raw)
        {
            var bytes = Encoding.UTF8.GetBytes(raw);
            var reader = new Utf8JsonReader(bytes, false, default);
            try
            {
                if (!Read(ref reader, JsonTokenType.StartArray) || !Read(ref reader, JsonTokenType.StartObject) ||
                    !Property(ref reader, "version"u8) || !Read(ref reader, JsonTokenType.String))
                    return null;
                var version = reader.GetString()!;
                if (version is not ("v0.9" or "v0.9.1") || !Property(ref reader, "updateComponents"u8) ||
                    !Read(ref reader, JsonTokenType.StartObject) || !Property(ref reader, "surfaceId"u8) ||
                    !Read(ref reader, JsonTokenType.String))
                    return null;
                var id = reader.GetString()!;
                if (!Property(ref reader, "components"u8) || !Read(ref reader, JsonTokenType.StartArray))
                    return null;
                var prefix = "{\"version\":\"" + version + "\",\"updateComponents\":{\"surfaceId\":\"" +
                    JsonEncodedText.Encode(id) + "\",\"components\":[";
                return new(Encoding.UTF8.GetCharCount(bytes.AsSpan(0, (int)reader.BytesConsumed)), prefix, id);
            }
            catch (Exception error) when (error is JsonException or InvalidOperationException)
            {
                return null;
            }

            static bool Read(ref Utf8JsonReader reader, JsonTokenType type) => reader.Read() && reader.TokenType == type;
            static bool Property(ref Utf8JsonReader reader, ReadOnlySpan<byte> name) =>
                Read(ref reader, JsonTokenType.PropertyName) && reader.ValueTextEquals(name);
        }

        internal bool Advance(DirectJsonStream owner, List<StreamPart> output)
        {
            var body = owner._body;
            var remaining = body.ToString(_offset, body.Length - _offset).TrimStart();
            if (remaining.Length == 0)
                return true;
            if (_complete.Count != 0)
            {
                if (!remaining.StartsWith(','))
                    return remaining[0] != ']';
                remaining = remaining[1..].TrimStart();
            }

            var bytes = Encoding.UTF8.GetBytes("[" + remaining);
            var reader = new Utf8JsonReader(bytes, false, ArrayReader);
            var end = 0;
            try
            {
                while (reader.Read())
                {
                    if (reader.CurrentDepth == 0 && reader.TokenType == JsonTokenType.EndArray)
                        return false;
                    if (reader.CurrentDepth == 1 && reader.TokenType == JsonTokenType.EndObject)
                        end = (int)reader.BytesConsumed;
                }
            }
            catch (JsonException)
            {
                return false;
            }

            if (end != 0)
            {
                var content = Encoding.UTF8.GetString(bytes.AsSpan(1, end - 1));
                if (!TryPatch(owner, content, complete: true, out var committed))
                    return false;
                _complete = _complete.AddRange(committed);
                foreach (var value in committed)
                {
                    using var document = JsonDocument.Parse(value);
                    _ids.Add(document.RootElement.GetProperty("id").GetString()!);
                }
                var prior = _partial;
                _partial = null;
                _offset = body.Length - remaining.Length + content.Length;
                if (committed.Count != 1 || committed[0] != prior)
                    Publish(owner, output, _complete);
                remaining = remaining[content.Length..].TrimStart();
                if (!remaining.StartsWith(','))
                    return true;
                remaining = remaining[1..].TrimStart();
            }

            if (remaining.StartsWith('{') && TryPatch(owner, remaining, complete: false, out var partial) && partial.Count == 1)
            {
                if (_partial != partial[0])
                {
                    _partial = partial[0];
                    Publish(owner, output, _complete.Add(_partial));
                }
            }
            return true;
        }

        private bool TryPatch(DirectJsonStream owner, string value, bool complete, out List<string> components)
        {
            components = [];
            var messages = new List<WireMessage>();
            var issue = complete ? DecodeLegacy(prefix + value + Suffix, messages) :
                owner.Preview(prefix + value, messages, out _, out _);
            if (issue is not null || messages.Count != 1)
                return false;
            var message = messages[0];
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var component in message.Payload.GetProperty("components").EnumerateArray())
            {
                var id = component.GetProperty("id").GetString()!;
                if (_ids.Contains(id) || !ids.Add(id))
                    return false;
                components.Add(component.GetRawText());
            }
            if (!complete && components.Count == 1 && components[0] == _partial)
                return true;
            var state = owner._legacy!.ForkForStreaming();
            if (state.ApplyDecoded(message.Envelope, out _) is not null)
                return false;
            owner._legacy.CommitFrom(state);
            return true;
        }

        private void Publish(DirectJsonStream owner, List<StreamPart> output, ImmutableList<string> entries)
        {
            owner._surfaces.Add(surfaceId);
            var previous = Published;
            Published = new CumulativeArrayMessage("updateComponents", prefix, entries);
            if (previous is not null && output.Count > 0 && ReferenceEquals(output[^1].Messages, previous))
                output[^1] = new(Messages: Published);
            else
                output.Add(new(Messages: Published));
        }
    }
}
