using System.Collections;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>One delta from a legacy Direct JSON response.</summary>
/// <param name="Text">Conversational text.</param>
/// <param name="Messages">Ordered, owned legacy agent envelopes.</param>
/// <param name="Error">A diagnostic for a rejected block when recovery is enabled.</param>
public sealed record LegacyStreamPart(string? Text = null, IReadOnlyList<JsonElement>? Messages = null, A2uiDiagnostic? Error = null);

/// <summary>Incrementally validates and reads A2UI 0.9 and 0.9.1 Direct JSON responses.</summary>
public sealed class LegacyDirectJsonStream
{
    private readonly DirectJsonStream _stream;

    /// <summary>Starts a response against the supplied headless legacy state.</summary>
    /// <param name="state">The state to update as deltas are emitted.</param>
    /// <param name="progressiveKeys">Property names whose string values may be emitted before completion.</param>
    /// <param name="wrapped">Whether the response uses Direct JSON sentinel tags.</param>
    /// <param name="continueAfterRejectedBlock">Whether a rejected block produces an error part and scanning resumes.</param>
    /// <param name="maxCharacters">Maximum UTF-16 code units per response.</param>
    public LegacyDirectJsonStream(LegacySurfaceState state, IEnumerable<string>? progressiveKeys = null, bool wrapped = true,
        bool continueAfterRejectedBlock = false, int maxCharacters = 1_048_576)
    {
        _stream = new DirectJsonStream(state, progressiveKeys, wrapped, continueAfterRejectedBlock, maxCharacters);
    }

    /// <summary>Preserves conversational whitespace and combines text immediately before a payload with that payload.</summary>
    public bool PreserveTextWhitespace
    {
        get => _stream.PreserveLegacyText;
        init => _stream.PreserveLegacyText = value;
    }

    /// <summary>Reports invalid complete messages when their JSON object closes.</summary>
    public bool ReportCompleteMessageErrors
    {
        get => _stream.ReportLegacyMessageErrors;
        init => _stream.ReportLegacyMessageErrors = value;
    }

    /// <summary>Repairs mismatched closing delimiters in complete legacy payloads and accepts a new block after an abandoned one.</summary>
    public bool RepairMalformedBlocks
    {
        get => _stream.RepairLegacyBlocks;
        init => _stream.RepairLegacyBlocks = value;
    }

    /// <summary>Suppresses deletions that target a surface absent from the legacy state.</summary>
    public bool IgnoreUnknownSurfaceDeletes
    {
        get => _stream.IgnoreLegacyUnknownDeletes;
        init => _stream.IgnoreLegacyUnknownDeletes = value;
    }

    /// <summary>Defers updates for an uncreated surface and preserves early data-model emissions.</summary>
    public bool AllowEarlySurfaceUpdates
    {
        get => _stream.AllowLegacyEarlyUpdates;
        init => _stream.AllowLegacyEarlyUpdates = value;
    }

    /// <summary>Emits fully parsed data-model fields while a following field is incomplete.</summary>
    public bool PreviewCompleteDataFields
    {
        get => _stream.PreviewLegacyDataFields;
        init => _stream.PreviewLegacyDataFields = value;
    }

    /// <summary>Emits reachable components in dependency order, with loading rows when the catalogue supports them.</summary>
    public bool ProjectReachableComponents
    {
        get => _stream.ProjectLegacyComponents;
        init => _stream.ProjectLegacyComponents = value;
    }

    /// <summary>Uses the last valid version in the block for legacy update envelopes that omit it.</summary>
    public bool InheritMissingEnvelopeVersion
    {
        get => _stream.InheritLegacyVersion;
        init => _stream.InheritLegacyVersion = value;
    }

    /// <summary>Whether the parser is currently reading a payload block.</summary>
    public bool InBlock => _stream.InBlock;

    /// <summary>Consumes one chunk and transfers responsibility for delivering the returned deltas to the caller.</summary>
    /// <param name="chunk">The next response segment.</param>
    /// <param name="parts">The ordered deltas accepted at this boundary.</param>
    /// <param name="final">Whether this is the final chunk.</param>
    /// <param name="cancellationToken">Cancels before processing this chunk.</param>
    /// <returns>The terminal diagnostic, or null on success.</returns>
    public A2uiDiagnostic? Read(string chunk, out IReadOnlyList<LegacyStreamPart> parts, bool final = false,
        CancellationToken cancellationToken = default)
    {
        var error = _stream.Read(chunk, out var decoded, final, cancellationToken);
        var output = new List<LegacyStreamPart>(decoded.Count);
        foreach (var part in decoded)
        {
            var messages = part.Messages is null ? null :
                new LegacyMessageList(part.Messages);
            if (PreserveTextWhitespace && messages is not null && output.Count != 0 &&
                output[^1] is { Text: not null, Messages: null, Error: null } previous)
                output[^1] = previous with { Messages = messages };
            else
                output.Add(new(part.Text, messages, part.Error));
        }
        parts = output.AsReadOnly();
        return error;
    }
    private sealed class LegacyMessageList(IReadOnlyList<WireMessage> messages) : IReadOnlyList<JsonElement>
    {
        public int Count => messages.Count;
        public JsonElement this[int index] => messages[index].Envelope;
        public IEnumerator<JsonElement> GetEnumerator() => messages.Select(message => message.Envelope).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

}

public sealed partial class DirectJsonStream
{
    internal bool PreserveLegacyText { get; set; }
    internal bool ReportLegacyMessageErrors { get; set; }
    internal bool RepairLegacyBlocks { get; set; }
    internal bool IgnoreLegacyUnknownDeletes { get; set; }
    internal bool AllowLegacyEarlyUpdates { get; set; }
    internal bool PreviewLegacyDataFields { get; set; }
    internal bool ProjectLegacyComponents { get; set; }
    private Dictionary<string, Dictionary<string, string>> _legacyProjection = new(StringComparer.Ordinal);
    internal bool InheritLegacyVersion { get; set; }
    private string? _legacyWireVersion;
    private Dictionary<string, IReadOnlyList<WireMessage>> _earlyUpdates = new(StringComparer.Ordinal);
    private LegacyComponentPreview? _legacyComponentPreview;
    private bool _legacyPreviewRejected;

    internal DirectJsonStream(LegacySurfaceState state, IEnumerable<string>? progressiveKeys, bool wrapped,
        bool recover, int maxCharacters)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCharacters);
        _legacy = state ?? throw new ArgumentNullException(nameof(state));
        _keys = new(progressiveKeys ?? [], StringComparer.Ordinal);
        _wrapped = wrapped;
        _recover = recover;
        _limit = maxCharacters;
        InBlock = !wrapped;
    }

    private static A2uiDiagnostic? DecodeLegacy(string raw, List<WireMessage> messages, string? inheritedVersion = null, bool inherit = false)
    {
        if (DirectJson.ParseV091Payload(raw, out var payload, normaliseApostrophes: false) is { } error)
            return error;
        foreach (var entry in payload.EnumerateArray())
        {
            var bytes = Encoding.UTF8.GetBytes(entry.GetRawText());
            if (inheritedVersion is not null && entry.ValueKind == JsonValueKind.Object && !entry.TryGetProperty("version", out _) &&
                (entry.TryGetProperty("updateComponents", out _) || entry.TryGetProperty("updateDataModel", out _)))
            {
                var updated = JsonNode.Parse(entry.GetRawText())!.AsObject();
                updated["version"] = inheritedVersion;
                bytes = Encoding.UTF8.GetBytes(updated.ToJsonString());
            }
            if (LegacyWire.ReadAgentMessage(bytes, out var envelope) is { } diagnostic)
                return diagnostic;
            if (inherit)
                inheritedVersion = envelope.GetProperty("version").GetString();
            messages.Add(WireMessage.FromLegacyEnvelope(envelope));
        }
        return null;
    }

    private A2uiDiagnostic? FlushLegacy(bool closed, List<StreamPart> output, Func<A2uiDiagnostic, A2uiDiagnostic?> reject)
    {
        if (!closed && !_legacyPreviewRejected && _emitted.Count == 0 &&
            !ReportLegacyMessageErrors && !RepairLegacyBlocks && !IgnoreLegacyUnknownDeletes && !AllowLegacyEarlyUpdates && !ProjectLegacyComponents && !InheritLegacyVersion)
        {
            if (_legacyComponentPreview is null && _body.Length <= 1024)
                _legacyComponentPreview = LegacyComponentPreview.TryStart(_body.ToString());
            if (_legacyComponentPreview is { } preview && preview.Advance(this, output))
                return null;
        }
        if (_legacyComponentPreview is { } previous)
        {
            if (previous.Published is { } published)
                _emitted.Add(published[0].Envelope.GetRawText());
            _legacyComponentPreview = null;
            _legacyPreviewRejected = true;
        }

        var raw = DirectJson.Clean(_body.ToString());
        if (RepairLegacyBlocks)
            raw = RepairLegacySeparators(raw);
        if (raw.Length == 0 && !closed)
            return null;
        var candidates = new List<WireMessage>();
        var complete = 0;
        var completeEnd = 0;
        var diagnostic = closed ? DecodeAll(raw, candidates) : Preview(raw, candidates, out completeEnd, out complete);
        if (!closed && diagnostic is null && PreviewLegacyDataFields && candidates.Count == complete)
            PreviewLegacyData(raw[completeEnd..], candidates);
        if (closed && RepairLegacyBlocks && diagnostic?.Code == "ParseError")
        {
            candidates.Clear();
            diagnostic = DecodeAll(RepairLegacyDelimiters(raw), candidates);
        }
        if (diagnostic is not null && (closed || ReportLegacyMessageErrors))
            return reject(ReportLegacyMessageErrors && diagnostic.Code == "ValidationError"
                ? diagnostic with { Message = "Validation failed: " + diagnostic.Message }
                : diagnostic);

        var accepted = new List<WireMessage>();
        LegacySurfaceState? candidate = null;
        var touched = new HashSet<string>(StringComparer.Ordinal);
        var projections = ProjectLegacyComponents
            ? new Dictionary<string, Dictionary<string, string>>(_legacyProjection, StringComparer.Ordinal) : null;
        var deferred = AllowLegacyEarlyUpdates
            ? new Dictionary<string, IReadOnlyList<WireMessage>>(_earlyUpdates, StringComparer.Ordinal) : null;
        for (var i = 0; i < candidates.Count; i++)
        {
            var message = candidates[i];
            if (i < _emitted.Count && message.Envelope.GetRawText() == _emitted[i])
                continue;
            var surfaceId = message.Payload.GetProperty("surfaceId").GetString()!;
            if (IgnoreLegacyUnknownDeletes && message.Kind == "deleteSurface" &&
                !(candidate ?? _legacy!).TryGetSurface(surfaceId, out _, out _))
            {
                TrackLegacyMessage(i, message);
                continue;
            }
            if (deferred is not null && message.Kind is "updateComponents" or "updateDataModel" &&
                !(candidate ?? _legacy!).TryGetSurface(surfaceId, out _, out _))
            {
                deferred[surfaceId] = deferred.TryGetValue(surfaceId, out var early) ? [.. early, message] : [message];
                if (message.Kind == "updateDataModel")
                {
                    var delta = PreviewLegacyDataFields && i < _emitted.Count ? EarlyDataDelta(message, _emitted[i]) : message;
                    if (delta is not null)
                        accepted.Add(delta);
                }
                TrackLegacyMessage(i, message);
                continue;
            }
            candidate ??= _legacy!.ForkForStreaming();
            if (candidate.ApplyDecoded(message.Envelope, out _) is { } issue)
            {
                if (closed || ReportLegacyMessageErrors && i < complete)
                    return reject(issue with { Code = "ValidationError" });
                break;
            }
            touched.Add(surfaceId);
            if (projections is not null && message.Kind == "updateComponents")
            {
                if (ProjectLegacyUpdate(message, candidate, surfaceId, projections, partial: !closed && i >= complete,
                    openChildren: raw.TrimEnd().EndsWith('[')) is { } projection)
                    accepted.Add(projection);
            }
            else
            {
                if (message.Kind == "deleteSurface")
                    projections?.Remove(surfaceId);
                accepted.Add(message);
            }
            TrackLegacyMessage(i, message);
            if (message.Kind == "createSurface" && deferred?.Remove(surfaceId, out var queued) == true)
                foreach (var update in queued)
                {
                    if (candidate.ApplyDecoded(update.Envelope, out _) is { } deferredError)
                        return reject(deferredError with { Code = "ValidationError" });
                    if (update.Kind == "updateComponents")
                    {
                        var projection = projections is null ? update : ProjectLegacyUpdate(update, candidate, surfaceId,
                            projections, partial: false, openChildren: false);
                        if (projection is not null)
                            accepted.Add(projection);
                    }
                }
        }
        if (closed && !ProjectLegacyComponents)
        {
            touched.UnionWith(_surfaces);
            foreach (var id in touched)
                if ((candidate ?? _legacy!).ValidateCompleteGraph(id) is { } graph)
                    return reject(graph with { Code = "ValidationError" });
        }
        if (deferred is not null)
            _earlyUpdates = deferred;
        if (projections is not null)
            _legacyProjection = projections;
        if (candidate is not null)
            _legacy!.CommitFrom(candidate);
        _surfaces.UnionWith(touched);
        if (accepted.Count != 0)
        {
            output.Add(new(Messages: accepted.AsReadOnly()));
        }
        return null;
    }

    private static WireMessage? ProjectLegacyUpdate(WireMessage message, LegacySurfaceState state, string surfaceId,
        Dictionary<string, Dictionary<string, string>> projections, bool partial, bool openChildren)
    {
        if (!state.TryGetSurface(surfaceId, out var surface, out _) || surface is null)
            return null;
        var catalog = state.GetSurfaceCatalog(surface);
        var supportsLoadingRow = catalog.TryGetComponentSchema("Row", out _);
        var projection = new Dictionary<string, string>(StringComparer.Ordinal);
        var ordered = new List<JsonObject>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        if (!Visit(surface.RootComponentId))
            return null;

        projections.TryGetValue(surfaceId, out var previous);
        var replaceLoadingBranch = previous is not null && previous.Keys.Any(id => id.StartsWith("loading_", StringComparison.Ordinal)) &&
            (!previous.TryGetValue(surface.RootComponentId, out var priorRoot) || priorRoot != projection[surface.RootComponentId]);
        var changes = ordered.Where(component =>
        {
            var id = component["id"]!.GetValue<string>();
            return replaceLoadingBranch || previous is null || !previous.TryGetValue(id, out var value) || projection[id] != value;
        }).ToArray();
        projections[surfaceId] = projection;
        if (changes.Length == 0)
            return null;

        var envelope = JsonNode.Parse(message.Envelope.GetRawText())!;
        envelope["updateComponents"]!["components"] = new JsonArray(changes);
        return WireMessage.FromLegacyEnvelope(ProtocolSchemas.Parse(envelope.ToJsonString()));

        bool Visit(string id)
        {
            if (visited.Contains(id))
                return true;
            if (!surface.Components.TryGetValue(id, out var source) ||
                partial && source.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Object &&
                !children.EnumerateObject().Any())
                return false;
            visited.Add(id);
            var component = JsonNode.Parse(source.GetRawText())!.AsObject();
            var loadingRows = new List<JsonObject>();
            if (supportsLoadingRow && partial && openChildren && component["children"] is JsonArray { Count: 0 } childrenList)
            {
                var pendingId = "loading_children_" + id;
                if (!surface.Components.ContainsKey(pendingId))
                {
                    childrenList.Add((JsonNode?)JsonValue.Create(pendingId));
                    loadingRows.Add(LoadingRow(pendingId));
                }
            }
            foreach (var edge in ComponentGraph.GetLegacyChildren(source, catalog).Distinct())
            {
                if (Visit(edge.Id))
                    continue;
                if (!supportsLoadingRow || !DataPointer.TryParse(edge.Path, out var segments) || segments.Length == 0)
                    return false;
                var loadingId = "loading_" + edge.Id;
                if (surface.Components.ContainsKey(loadingId))
                    return false;
                var parent = (JsonNode)component;
                foreach (var segment in segments[..^1])
                    parent = parent is JsonArray array ? array[int.Parse(segment, System.Globalization.CultureInfo.InvariantCulture)]! : parent[segment]!;
                if (parent is JsonArray list)
                    list[int.Parse(segments[^1], System.Globalization.CultureInfo.InvariantCulture)] = loadingId;
                else
                    parent[segments[^1]] = loadingId;
                loadingRows.Add(LoadingRow(loadingId));
            }

            Add(component);
            foreach (var row in loadingRows)
                Add(row);
            return true;
        }

        void Add(JsonObject component)
        {
            var id = component["id"]!.GetValue<string>();
            if (projection.TryAdd(id, component.ToJsonString()))
                ordered.Add(component);
        }

        static JsonObject LoadingRow(string id) => new() { ["id"] = id, ["component"] = "Row", ["children"] = new JsonArray() };
    }

    private static WireMessage? EarlyDataDelta(WireMessage message, string prior)
    {
        using var previous = JsonDocument.Parse(prior);
        if (!previous.RootElement.TryGetProperty("updateDataModel", out var update) ||
            !update.TryGetProperty("value", out var oldValue) || oldValue.ValueKind != JsonValueKind.Object ||
            !message.Payload.TryGetProperty("value", out var current) || current.ValueKind != JsonValueKind.Object)
            return message;

        var changed = new System.Text.Json.Nodes.JsonObject();
        foreach (var property in current.EnumerateObject())
            if (!oldValue.TryGetProperty(property.Name, out var value) || property.Value.GetRawText() != value.GetRawText())
                changed[property.Name] = System.Text.Json.Nodes.JsonNode.Parse(property.Value.GetRawText());
        if (changed.Count == 0)
            return null;
        var envelope = System.Text.Json.Nodes.JsonNode.Parse(message.Envelope.GetRawText())!;
        envelope["updateDataModel"]!["value"] = changed;
        return WireMessage.FromLegacyEnvelope(ProtocolSchemas.Parse(envelope.ToJsonString()));
    }

    private static void PreviewLegacyData(string source, List<WireMessage> candidates)
    {
        var raw = source.TrimStart(' ', '\r', '\n', '\t', '[', ',');
        if (!raw.StartsWith('{'))
            return;
        var bytes = Encoding.UTF8.GetBytes(raw);
        var reader = new Utf8JsonReader(bytes, isFinalBlock: false, new JsonReaderState());
        var closures = new Stack<char>();
        var end = 0;
        var needed = "";
        try
        {
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject: closures.Push('}'); break;
                    case JsonTokenType.StartArray: closures.Push(']'); break;
                    case JsonTokenType.EndObject:
                    case JsonTokenType.EndArray: closures.Pop(); break;
                    case JsonTokenType.PropertyName: continue;
                }
                end = (int)reader.BytesConsumed;
                needed = new string(closures.ToArray());
            }
        }
        catch (JsonException)
        {
            return;
        }
        if (end == 0)
            return;
        var preview = new List<WireMessage>();
        if (DecodeLegacy(Encoding.UTF8.GetString(bytes.AsSpan(0, end)) + needed, preview) is null &&
            preview.Count == 1 && preview[0].Kind == "updateDataModel" &&
            preview[0].Payload.TryGetProperty("value", out var data) && data.ValueKind == JsonValueKind.Object &&
            data.EnumerateObject().Any())
            candidates.Add(preview[0]);
    }

    private void TrackLegacyMessage(int index, WireMessage message)
    {
        var raw = message.Envelope.GetRawText();
        if (InheritLegacyVersion)
            _legacyWireVersion = message.Envelope.GetProperty("version").GetString();
        if (index < _emitted.Count)
            _emitted[index] = raw;
        else
            _emitted.Add(raw);
    }

    private static string RepairLegacySeparators(string raw)
    {
        var output = new StringBuilder(raw.Length);
        var containers = new Stack<char>();
        var previous = '\0';
        var quoted = false;
        var escaped = false;
        foreach (var character in raw)
        {
            if (quoted)
            {
                if (escaped)
                    escaped = false;
                else if (character == '\\')
                    escaped = true;
                else if (character == '"')
                    quoted = false;
            }
            else
            {
                if (character == '{' && previous == '}' && containers.TryPeek(out var parent) && parent == '[')
                    output.Append(',');
                if (character is '[' or '{')
                    containers.Push(character);
                else if (character is ']' or '}' && containers.Count != 0)
                    containers.Pop();
                else if (character == '"')
                    quoted = true;
                if (!char.IsWhiteSpace(character))
                    previous = character;
            }
            output.Append(character);
        }
        return output.ToString();
    }

    private static string RepairLegacyDelimiters(string raw)
    {
        var output = new StringBuilder(raw.Length);
        var closers = new Stack<char>();
        var quoted = false;
        var escaped = false;
        for (var index = 0; index < raw.Length; index++)
        {
            var value = raw[index];
            if (quoted)
            {
                output.Append(value);
                if (escaped)
                    escaped = false;
                else if (value == '\\')
                    escaped = true;
                else if (value == '"')
                    quoted = false;
                continue;
            }
            switch (value)
            {
                case '"':
                    quoted = true;
                    break;
                case '[':
                    closers.Push(']');
                    break;
                case '{':
                    closers.Push('}');
                    break;
                case ']':
                case '}':
                    if (!closers.TryPeek(out var expected))
                        continue;
                    var following = raw.AsSpan(index + 1).TrimStart();
                    if (expected != value && !following.IsEmpty && following[0] == expected)
                        continue;
                    if (!closers.Contains(value))
                        continue;
                    while (closers.Peek() != value)
                        output.Append(closers.Pop());
                    closers.Pop();
                    break;
            }
            output.Append(value);
        }
        if (!quoted)
            foreach (var closing in closers)
                output.Append(closing);
        return output.ToString();
    }

    private static string HealLegacyString(string prefix, string partial)
    {
        // Trim a pending escape, including a high surrogate waiting for its low surrogate.
        for (var index = 0; index < partial.Length; index++)
        {
            if (partial[index] != '\\')
                continue;
            var start = index;
            if (++index == partial.Length)
                return prefix + partial[..start];
            if (partial[index] != 'u')
                continue;
            if (partial.Length - index <= 4)
                return prefix + partial[..start];
            if (ushort.TryParse(partial.AsSpan(index + 1, 4), System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out var scalar) && char.IsHighSurrogate((char)scalar))
            {
                if (partial.Length - index < 11)
                    return prefix + partial[..start];
                index += 6;
            }
            index += 4;
        }
        return prefix + partial;
    }
}
