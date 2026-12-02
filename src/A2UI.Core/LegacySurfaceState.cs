using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace A2UI.Core;

/// <summary>Tracks headless A2UI 0.9 and 0.9.1 surface state. Callers serialise access.</summary>
public sealed class LegacySurfaceState
{
    private static readonly JsonElement EmptyObject = ProtocolSchemas.Parse("{}");
    private static readonly JsonElement Null = ProtocolSchemas.Parse("null");
    private readonly Dictionary<string, LegacyCatalog> _catalogues;
    private readonly Dictionary<string, Surface> _surfaces = new(StringComparer.Ordinal);
    private readonly bool _validateCatalogue;
    private readonly bool _validateGraph;
    private long _retainedBytes;
    private bool _streaming;
    internal event Action<string>? SnapshotChanged;

    /// <summary>Creates a legacy state tracker for the supplied catalogue IDs.</summary>
    /// <param name="catalogues">Available catalogues keyed by the IDs accepted on the wire.</param>
    /// <param name="validateCatalogue">Whether to check merged components and themes against their catalogue schemas.</param>
    /// <remarks>This overload allows incomplete component trees while updates arrive.</remarks>
    public LegacySurfaceState(IReadOnlyDictionary<string, LegacyCatalog> catalogues, bool validateCatalogue = true)
        : this(catalogues, validateCatalogue, validateGraph: false) { }

    /// <summary>Creates a legacy state tracker with optional strict graph checks.</summary>
    /// <param name="catalogues">Available catalogues keyed by the IDs accepted on the wire.</param>
    /// <param name="validateCatalogue">Whether to check merged component and theme schemas.</param>
    /// <param name="validateGraph">Whether each component update must form a complete, reachable root tree.</param>
    public LegacySurfaceState(IReadOnlyDictionary<string, LegacyCatalog> catalogues, bool validateCatalogue, bool validateGraph)
    {
        ArgumentNullException.ThrowIfNull(catalogues);
        _catalogues = new(catalogues, StringComparer.Ordinal);
        _validateCatalogue = validateCatalogue;
        _validateGraph = validateGraph;
    }

    internal LegacySurfaceState ForkForStreaming()
    {
        var fork = new LegacySurfaceState(_catalogues, validateCatalogue: _validateCatalogue, validateGraph: false)
        {
            _retainedBytes = _retainedBytes,
            _streaming = _validateCatalogue
        };
        foreach (var surface in _surfaces)
            fork._surfaces.Add(surface.Key, surface.Value);
        return fork;
    }

    internal void CommitFrom(LegacySurfaceState candidate)
    {
        var observer = SnapshotChanged;
        var changed = observer is null ? null : _surfaces.Keys.Union(candidate._surfaces.Keys, StringComparer.Ordinal)
            .Where(id => !ReferenceEquals(_surfaces.GetValueOrDefault(id), candidate._surfaces.GetValueOrDefault(id))).ToArray();
        _surfaces.Clear();
        foreach (var surface in candidate._surfaces)
            _surfaces.Add(surface.Key, surface.Value);
        _retainedBytes = candidate._retainedBytes;
        if (changed is not null)
            foreach (var id in changed)
                observer!(id);
    }

    internal LegacyCatalog GetSurfaceCatalog(SurfaceSnapshot surface) => _catalogues[surface.CatalogId!];

    internal A2uiDiagnostic? ValidateCompleteGraph(string id) =>
        _validateCatalogue && _surfaces.TryGetValue(id, out var surface) && surface.Snapshot.Components.Count != 0
            ? ComponentGraph.ValidateLegacy(surface.Snapshot, _catalogues[surface.Snapshot.CatalogId!])
            : null;

    /// <summary>Reads the committed state of a live surface.</summary>
    /// <param name="id">The surface ID.</param>
    /// <param name="snapshot">The surface state, or null when absent.</param>
    /// <param name="theme">The owned theme JSON, or an undefined value when omitted.</param>
    /// <returns>Whether the surface exists.</returns>
    public bool TryGetSurface(string id, out SurfaceSnapshot? snapshot, out JsonElement theme)
    {
        var exists = _surfaces.TryGetValue(id, out var surface);
        snapshot = surface?.Snapshot;
        theme = surface?.Theme ?? default;
        return exists;
    }

    /// <summary>Collects data models from live surfaces that requested synchronisation.</summary>
    /// <param name="version">The requested output version, <c>v0.9</c> or <c>v0.9.1</c>.</param>
    /// <returns>Owned metadata, or null when no surface opted in.</returns>
    public JsonElement? GetRendererDataModel(string version)
    {
        if (version is not ("v0.9" or "v0.9.1"))
            throw new ArgumentOutOfRangeException(nameof(version));

        var surfaces = new JsonObject();
        foreach (var surface in _surfaces.Values)
            if (surface.Snapshot.SendDataModel)
                surfaces[surface.Snapshot.Id] = JsonNode.Parse(surface.Snapshot.DataModel.GetRawText());

        return surfaces.Count == 0 ? null :
            ProtocolSchemas.Parse(new JsonObject { ["version"] = version, ["surfaces"] = surfaces }.ToJsonString());
    }

    /// <summary>Applies one legacy agent message atomically.</summary>
    /// <param name="utf8">One encoded legacy agent envelope.</param>
    /// <param name="rendererError">An owned legacy integrity error envelope when applicable.</param>
    /// <returns>A diagnostic when the operation was rejected.</returns>
    public A2uiDiagnostic? Apply(ReadOnlyMemory<byte> utf8, out JsonElement? rendererError) =>
        Apply(utf8, out rendererError, out _);

    /// <summary>Applies one legacy agent message and returns the first component schema detail when available.</summary>
    /// <param name="utf8">One encoded legacy agent envelope.</param>
    /// <param name="rendererError">The legacy renderer error envelope when applicable.</param>
    /// <param name="validationDetail">The component-local schema diagnostic, or null.</param>
    /// <returns>A diagnostic when the operation was rejected.</returns>
    public A2uiDiagnostic? Apply(ReadOnlyMemory<byte> utf8, out JsonElement? rendererError, out A2uiDiagnostic? validationDetail)
    {
        validationDetail = null;
        rendererError = null;
        if (LegacyWire.ReadAgentMessage(utf8, out var envelope) is { } error)
            return error;

        if (ApplyDecoded(envelope, out rendererError, out validationDetail) is { } rejection)
            return rejection;
        if (SnapshotChanged is { } observer)
        {
            var operation = envelope.EnumerateObject().First(member => !member.NameEquals("version"));
            observer(operation.Value.GetProperty("surfaceId").GetString()!);
        }
        return null;
    }

    internal A2uiDiagnostic? ApplyDecoded(JsonElement envelope, out JsonElement? rendererError) =>
        ApplyDecoded(envelope, out rendererError, out _);

    private A2uiDiagnostic? ApplyDecoded(JsonElement envelope, out JsonElement? rendererError, out A2uiDiagnostic? validationDetail)
    {
        rendererError = null;
        validationDetail = null;
        var operation = envelope.EnumerateObject().First(member => !member.NameEquals("version"));
        var body = operation.Value;
        var id = body.GetProperty("surfaceId").GetString()!;
        var exists = _surfaces.TryGetValue(id, out var current);
        if (operation.NameEquals("createSurface"))
        {
            var catalogId = body.GetProperty("catalogId").GetString()!;
            if (!_catalogues.TryGetValue(catalogId, out var catalogue))
                return new("CatalogError", "/createSurface/catalogId", $"Catalog not found: {catalogId}");
            var theme = body.TryGetProperty("theme", out var suppliedTheme) ? suppliedTheme.Clone() : default;
            if (_validateCatalogue && theme.ValueKind != JsonValueKind.Undefined &&
                catalogue.ValidateTheme(theme) is { } themeError)
            {
                var path = "/theme" + themeError.Path;
                var reason = $"Validation failed for theme on surface '{id}' at '{path}': {themeError.Message}";
                rendererError = CreateErrorEnvelope(envelope, id, "VALIDATION_FAILED", reason, path);
                return new("ValidationError", path, reason);
            }
            if (exists)
                return IntegrityError(envelope, id, $"Surface {id} already exists", out rendererError);
            if (_surfaces.Count >= 256)
                return new("ResourceLimit", "", "The session exceeds the live surface limit.");
            var send = body.TryGetProperty("sendDataModel", out var flag) && flag.GetBoolean();
            var snapshot = new SurfaceSnapshot(id, catalogId, send, EmptyObject,
                ImmutableDictionary<string, JsonElement>.Empty.WithComparers(StringComparer.Ordinal));
            var size = EncodedSize(theme) + Encoding.UTF8.GetByteCount(id) + Encoding.UTF8.GetByteCount(catalogId) + 2L;
            return Store(id, new(snapshot, theme, size), 0);
        }
        if (operation.NameEquals("deleteSurface"))
        {
            if (exists)
            {
                _retainedBytes -= current!.Bytes;
                _surfaces.Remove(id);
            }
            return null;
        }
        if (!exists)
            return IntegrityError(envelope, id, $"Surface not found for message: {id}", out rendererError);

        if (operation.NameEquals("updateDataModel"))
            return UpdateData(current!, body);
        var result = UpdateComponents(current!, body, out validationDetail);
        if (result?.Code is "circularReference" or "graphDepth" or "danglingReference" or "orphanComponent" or "duplicateComponent")
        {
            var recursive = result.Code is "circularReference" or "graphDepth";
            rendererError = CreateErrorEnvelope(envelope, id, recursive ? "RECURSION_LIMIT_EXCEEDED" : "INTEGRITY_ERROR", result.Message);
        }
        else if (result is { Code: "componentSchema" })
            rendererError = CreateErrorEnvelope(envelope, id, "VALIDATION_FAILED", result.Message, result.Path);
        return result is null ? null : result with { Code = result.Code == "ResourceLimit" ? result.Code : "ValidationError" };
    }

    private A2uiDiagnostic? UpdateData(Surface surface, JsonElement update)
    {
        var snapshot = surface.Snapshot;
        var path = update.TryGetProperty("path", out var suppliedPath) ? suppliedPath.GetString()! : "/";
        DataPointer.TryParse(path, dropEmptySegments: true, out var segments);
        var value = update.TryGetProperty("value", out var supplied) ? supplied : Null;
        if (segments.Any(segment => segment is "__proto__" or "constructor" or "prototype"))
            return new("ValidationError", "/updateDataModel/path", "The path uses a forbidden key.");
        if (WireJson.ExceedsContainerDepth(value, segments.Length))
            return new("ValidationError", "/updateDataModel/value", "Global recursion limit exceeded.");
        if (!DataPointer.TryUpdate(snapshot.DataModel, segments, value, out var data) ||
            snapshot.SendDataModel && data.ValueKind != JsonValueKind.Object)
            return new("ValidationError", "/updateDataModel/path", "The data model cannot be updated at this pointer.");

        var bytes = surface.Bytes - EncodedSize(snapshot.DataModel) + EncodedSize(data);
        return Store(snapshot.Id, surface with { Snapshot = snapshot with { DataModel = data }, Bytes = bytes }, surface.Bytes);
    }

    private A2uiDiagnostic? UpdateComponents(Surface surface, JsonElement update, out A2uiDiagnostic? validationDetail)
    {
        validationDetail = null;
        var snapshot = surface.Snapshot;
        var components = ((ImmutableDictionary<string, JsonElement>)snapshot.Components).ToBuilder();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var bytes = surface.Bytes;
        var index = 0;
        var hasEdges = surface.HasEdges;
        var catalogue = _catalogues[snapshot.CatalogId!];
        foreach (var patch in update.GetProperty("components").EnumerateArray())
        {
            var path = WireJson.Path("/components", (index++).ToString(System.Globalization.CultureInfo.InvariantCulture));
            var id = patch.GetProperty("id").GetString()!;
            if (!seen.Add(id))
                return new("duplicateComponent", "/updateComponents/components", $"Duplicate component ID '{id}'.");
            var exists = components.TryGetValue(id, out var previous);
            var hasType = patch.TryGetProperty("component", out var type);
            if (hasType && type.ValueKind != JsonValueKind.String || !hasType && !exists)
                return new("ValidationError", "/updateComponents/components", $"Cannot create component {id} without a type.");
            if (!exists && components.Count == SurfaceSession.DefaultMaxComponentsPerSurface)
                return new("ResourceLimit", "", "The surface exceeds the component limit.");

            var merges = exists && (!hasType || type.GetString() == previous.GetProperty("component").GetString());
            var component = patch.Clone();
            if (merges)
            {
                var merged = JsonNode.Parse(previous.GetRawText())!.AsObject();
                foreach (var member in patch.EnumerateObject())
                    merged[member.Name] = JsonNode.Parse(member.Value.GetRawText());
                component = ProtocolSchemas.Parse(merged.ToJsonString());
            }
            if (_validateCatalogue)
            {
                if (FindFunctionDepthLimit(component, 0))
                    return new("graphDepth", path, "Maximum functionCall depth exceeded.");
                var definition = hasType && !_streaming ? patch : component;
                if (catalogue.ValidateComponent(definition) is { } error)
                {
                    validationDetail = error;
                    return new("componentSchema", path + error.Path,
                        $"Validation failed for component '{component.GetProperty("component").GetString()}': {error.Message}");
                }
            }
            foreach (var member in component.EnumerateObject())
                if (member.Name is "@metadata" or "@catalogId" or "@accessibility" &&
                    !DeclaresProperty(catalogue, component, member.Name))
                    return new("ValidationError", "/updateComponents/components", $"Unexpected component property '{member.Name}'.");

            hasEdges |= !hasEdges && ComponentGraph.LegacyHasChildren(component, catalogue);
            components[id] = component;
            bytes += EncodedSize(component) - EncodedSize(previous);
        }
        var candidate = snapshot with { Components = components.ToImmutable() };
        if ((_validateGraph || _streaming && hasEdges) &&
            ComponentGraph.ValidateLegacy(candidate, catalogue, progressive: _streaming) is { } graphError)
            return graphError;
        return Store(snapshot.Id, surface with { Snapshot = candidate, Bytes = bytes, HasEdges = hasEdges }, surface.Bytes);
    }

    private static bool FindFunctionDepthLimit(JsonElement value, int depth)
    {
        if (value.ValueKind == JsonValueKind.Array)
            return value.EnumerateArray().Any(item => FindFunctionDepthLimit(item, depth));
        if (!WireJson.IsObject(value))
            return false;
        if (value.TryGetProperty("call", out var call) && call.ValueKind == JsonValueKind.String)
            depth++;
        return depth > 5 || value.EnumerateObject().Any(member => FindFunctionDepthLimit(member.Value, depth));
    }

    private static bool DeclaresProperty(LegacyCatalog catalogue, JsonElement component, string name) =>
        catalogue.TryGetComponentSchema(component.GetProperty("component").GetString()!, out var schema) &&
        WireJson.IsObject(schema) && schema.TryGetProperty("properties", out var properties) &&
        WireJson.IsObject(properties) && properties.TryGetProperty(name, out _);

    private A2uiDiagnostic? Store(string id, Surface surface, long previousBytes)
    {
        var total = _retainedBytes - previousBytes + surface.Bytes;
        if (total > 32 * 1024 * 1024)
            return new("ResourceLimit", "", "The session exceeds its retained JSON byte limit.");
        _surfaces[id] = surface;
        _retainedBytes = total;
        return null;
    }

    private static A2uiDiagnostic IntegrityError(JsonElement envelope, string id, string message,
        out JsonElement? rendererError)
    {
        rendererError = CreateErrorEnvelope(envelope, id, "INTEGRITY_ERROR", message);
        return new("IntegrityError", "/surfaceId", message);
    }

    private static JsonElement CreateErrorEnvelope(JsonElement envelope, string id, string code, string message, string? path = null)
    {
        var error = new JsonObject { ["code"] = code, ["surfaceId"] = id, ["message"] = message };
        if (path is not null)
            error["path"] = path;
        return ProtocolSchemas.Parse(new JsonObject
        {
            ["version"] = envelope.GetProperty("version").GetString(),
            ["error"] = error
        }.ToJsonString());
    }

    private static int EncodedSize(JsonElement value) =>
        value.ValueKind == JsonValueKind.Undefined ? 0 : Encoding.UTF8.GetByteCount(value.GetRawText());

    private sealed record Surface(SurfaceSnapshot Snapshot, JsonElement Theme, long Bytes, bool HasEdges = false);
}
