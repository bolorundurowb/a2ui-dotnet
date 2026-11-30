using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace A2UI.Core;

/// <summary>The committed state of a surface at a point in time.</summary>
/// <param name="Id">The wire surface identifier.</param>
/// <param name="CatalogId">The default catalog identifier, if present.</param>
/// <param name="SendDataModel">Whether the surface requests synchronized data model snapshots.</param>
/// <param name="DataModel">The owned root data model value.</param>
/// <param name="Components">The registered component definitions by ID.</param>
public sealed record SurfaceSnapshot(
    string Id, string? CatalogId, bool SendDataModel, JsonElement DataModel,
    IReadOnlyDictionary<string, JsonElement> Components)
{
    /// <summary>The immutable canonical Surface container.</summary>
    public JsonElement Container => SurfaceContainer;
    /// <summary>The ID reserved for the root component.</summary>
    public string RootComponentId => "root";

    /// <summary>Resolves an absolute data pointer in this snapshot.</summary>
    /// <param name="path">The pointer, or "/" for the root.</param>
    /// <param name="value">The resolved JSON value, including explicit null.</param>
    /// <returns>Whether the path resolves.</returns>
    public bool TryGetData(string path, out JsonElement value)
    {
        value = default;
        return DataPointer.TryParse(path, out var segments) && DataPointer.TryGet(DataModel, segments, out value);
    }


    /// <summary>Resolves a binding in a collection occurrence's data scope.</summary>
    /// <param name="scope">The absolute pointer to the occurrence's data.</param>
    /// <param name="path">An absolute or relative pointer. An empty string or a dot selects the scope.</param>
    /// <param name="value">The resolved JSON value, including explicit null.</param>
    /// <returns>Whether the binding resolves.</returns>
    public bool TryGetScopedData(string scope, string path, out JsonElement value)
    {
        value = default;
        return TryResolveScope(scope, path, out var absolutePath) && TryGetData(absolutePath, out value);
    }

    internal static bool TryResolveScope(string scope, string path, out string absolutePath)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(path);

        var context = scope.Length > 1 ? scope.TrimEnd('/') : scope;
        absolutePath = path switch
        {
            "" or "." => context,
            _ when path.StartsWith('/') => path,
            _ when context == "/" => "/" + path,
            _ => context + "/" + path
        };
        return DataPointer.TryParse(scope, out _) && DataPointer.TryParse(absolutePath, out _);
    }

    private static readonly JsonElement SurfaceContainer = ProtocolSchemas.Parse("""{"component":"Surface","child":"root"}""");
}

/// <summary>A notification emitted after a surface mutation commits.</summary>
/// <param name="Kind">The operation that committed.</param>
/// <param name="SurfaceId">The affected surface identifier.</param>
/// <param name="Snapshot">The committed snapshot, or null after deletion.</param>
public sealed record SurfaceChange(string Kind, string SurfaceId, SurfaceSnapshot? Snapshot)
{
    /// <summary>The changed data pointer for a data write, or null for other operations.</summary>
    public string? DataPath { get; init; }
}

/// <summary>Owns one renderer session. Callers serialize access and supply one registry per configuration.</summary>
public sealed class SurfaceSession : IDisposable
{
    private static readonly JsonElement EmptyDataModel = ProtocolSchemas.Parse("{}");
    private const int MaxSurfaces = 256;
    private const int MaxRetainedBytes = 32 * 1024 * 1024;
    private readonly Dictionary<string, long> _surfaceBytes = new(StringComparer.Ordinal);
    private long _retainedBytes;
    private readonly Dictionary<string, SurfaceSnapshot> _surfaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ComponentGraph.LeafValidation> _leafValidation = new(StringComparer.Ordinal);
    private bool _notifying;
    private bool _disposed;
    private readonly CatalogRegistry _catalogs;
    private readonly GraphValidationOptions _graphValidation;
    private readonly int _maxComponentsPerSurface;

    /// <summary>The default maximum number of component definitions that may coexist on a surface.</summary>
    public const int DefaultMaxComponentsPerSurface = 10_000;

    /// <summary>Creates a session that accepts progressively delivered component trees.</summary>
    /// <param name="catalogs">The registry used for component and function validation.</param>
    public SurfaceSession(CatalogRegistry catalogs) : this(catalogs, GraphValidationOptions.Progressive) { }

    /// <summary>Creates a session with explicit topology validation rules.</summary>
    /// <param name="catalogs">The registry used for component and function validation.</param>
    /// <param name="graphValidation">The permitted forms of incomplete component trees.</param>
    public SurfaceSession(CatalogRegistry catalogs, GraphValidationOptions graphValidation)
        : this(catalogs, graphValidation, DefaultMaxComponentsPerSurface) { }

    /// <summary>Creates a session with explicit topology rules and a component limit for each surface.</summary>
    /// <param name="catalogs">The registry used for component and function validation.</param>
    /// <param name="graphValidation">The permitted forms of incomplete component trees.</param>
    /// <param name="maxComponentsPerSurface">The positive limit on component definitions per surface, including orphans.</param>
    /// <exception cref="ArgumentOutOfRangeException">The component limit is not positive.</exception>
    public SurfaceSession(CatalogRegistry catalogs, GraphValidationOptions graphValidation, int maxComponentsPerSurface)
    {
        _catalogs = catalogs ?? throw new ArgumentNullException(nameof(catalogs));
        _graphValidation = graphValidation ?? throw new ArgumentNullException(nameof(graphValidation));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxComponentsPerSurface);
        _maxComponentsPerSurface = maxComponentsPerSurface;
    }

    /// <summary>Creates an independent session initially sharing immutable committed snapshots.</summary>
    /// <returns>A session using the same configured catalog registry and graph policy.</returns>
    public SurfaceSession Fork()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var copy = new SurfaceSession(_catalogs, _graphValidation, _maxComponentsPerSurface);
        foreach (var surface in _surfaces)
            copy._surfaces.Add(surface.Key, surface.Value);
        foreach (var entry in _surfaceBytes)
            copy._surfaceBytes.Add(entry.Key, entry.Value);
        copy._retainedBytes = _retainedBytes;
        foreach (var graph in _leafValidation)
            copy._leafValidation.Add(graph.Key, graph.Value);
        return copy;
    }

    // Express can emit a provisional component before the model supplies its explicit ID.
    internal void RestoreComponent(string surfaceId, string componentId, JsonElement original)
    {
        if (!_surfaces.TryGetValue(surfaceId, out var surface))
            return;
        var components = (ImmutableDictionary<string, JsonElement>)surface.Components;
        var size = _surfaceBytes[surfaceId];
        if (components.TryGetValue(componentId, out var replaced))
            size -= EncodedSize(replaced);
        if (original.ValueKind != JsonValueKind.Undefined)
            size += EncodedSize(original);
        components = original.ValueKind == JsonValueKind.Undefined
            ? components.Remove(componentId)
            : components.SetItem(componentId, Own(original));
        Store(surface with { Components = components }, size);
        _leafValidation.Remove(surfaceId);
    }

    /// <summary>Checks the current component tree at the end of a progressive batch.</summary>
    /// <param name="surfaceId">The surface to check. Deleted surfaces have no tree to check.</param>
    /// <param name="cancellationToken">Cancels graph traversal.</param>
    /// <returns>A diagnostic if the committed graph is incomplete or invalid.</returns>
    public A2uiDiagnostic? ValidateCompleteGraph(string surfaceId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return TryGetSurface(surfaceId, out var surface)
            ? ComponentGraph.Validate(surface!, _catalogs, GraphValidationOptions.Strict, "", new(), cancellationToken)
            : null;
    }

    /// <summary>Runs synchronously after commit. Subscribers can read the committed state.</summary>
    public event Action<SurfaceChange>? Changed;

    internal event Func<SurfaceSnapshot, CancellationToken, A2uiDiagnostic?>? ValidateProjection;

    internal long RetainedByteHeadroom => MaxRetainedBytes - _retainedBytes;

    /// <summary>Looks up the current snapshot of a live surface.</summary>
    /// <param name="id">The wire surface identifier.</param>
    /// <param name="snapshot">The committed snapshot, if the surface exists.</param>
    /// <returns>Whether the surface exists.</returns>
    public bool TryGetSurface(string id, out SurfaceSnapshot? snapshot)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _surfaces.TryGetValue(id, out snapshot);
    }

    /// <summary>Projects the current mounted component tree with data scopes.</summary>
    /// <param name="surfaceId">The live surface identifier.</param>
    /// <param name="maxOccurrences">The maximum number of occurrences to project.</param>
    /// <param name="cancellationToken">Cancels traversal of the tree.</param>
    /// <returns>The root occurrence, or null when the surface or its root is absent.</returns>
    /// <exception cref="InvalidOperationException">The tree exceeds the occurrence limit.</exception>
    public ComponentOccurrence? GetComponentOccurrences(string surfaceId, int maxOccurrences = 10_000,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxOccurrences);
        return TryGetSurface(surfaceId, out var snapshot)
            ? ProjectOccurrences(snapshot!, maxOccurrences, cancellationToken)
            : null;
    }

    internal ComponentOccurrence? ProjectOccurrences(SurfaceSnapshot snapshot, int limit,
        CancellationToken cancellationToken, Func<string, JsonElement, IReadOnlyList<string>>? identifyItems = null) =>
        ComponentOccurrences.Resolve(snapshot, _catalogs, limit, cancellationToken, identifyItems);

    /// <summary>Collects the data models of the live surfaces that asked for synchronization with <c>sendDataModel</c>.</summary>
    /// <returns>The <c>surfaces</c> metadata to attach to each message that goes to the agent, or null when no surface opted in.</returns>
    /// <remarks>
    /// A session belongs to one agent connection, so the metadata only carries data that surface's owning agent created
    /// the surface for. Surfaces that did not opt in never appear. Two sessions never share surfaces, even with equal IDs.
    /// </remarks>
    public WireMetadata? GetRendererDataModel() => GetRendererDataModel(WireMessage.Version);

    /// <summary>Collects opted-in data models for the requested protocol version.</summary>
    /// <param name="protocolVersion">The exact wire version to report.</param>
    /// <returns>The renderer data model metadata, or null when no live surface matches.</returns>
    public WireMetadata? GetRendererDataModel(string protocolVersion)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(protocolVersion);
        if (protocolVersion != WireMessage.Version)
            return null;

        using var stream = new MemoryStream();
        var count = 0;
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("version", WireMessage.Version);
            writer.WriteStartObject("surfaces");
            foreach (var surface in _surfaces.Values.Where(item => item.SendDataModel).OrderBy(item => item.Id, StringComparer.Ordinal))
            {
                writer.WritePropertyName(surface.Id);
                surface.DataModel.WriteTo(writer);
                count++;
            }
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        if (count == 0)
            return null;
        if (!WireMetadata.TryDecode(stream.ToArray(), WireMetadataKind.RendererDataModel, out var metadata, out var problem))
            throw new InvalidOperationException($"The data models do not form valid metadata: {problem}");
        return metadata;
    }

    /// <summary>Applies a local data write using the same ordering and pointer semantics as a remote update.</summary>
    /// <param name="surfaceId">The identifier of the live surface.</param>
    /// <param name="path">The absolute pointer. Use "/" for the root.</param>
    /// <param name="value">The replacement JSON value. Null deletes the target.</param>
    /// <param name="cancellationToken">Cancels processing before commit.</param>
    /// <returns>The rejection diagnostic, or null on success.</returns>
    public A2uiDiagnostic? WriteData(string surfaceId, string path, JsonElement value,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (_notifying)
            return new("reentrantUpdate", "", "Complete the current notification before updating the session.");
        if (!_surfaces.TryGetValue(surfaceId, out var snapshot))
            return new("unknownSurface", "/surfaceId", $"Surface '{surfaceId}' does not exist.");
        if (value.ValueKind == JsonValueKind.Undefined)
            return new("invalidDataValue", "/value", "Expected a JSON value.");
        if (!WireJson.TryRead(System.Text.Encoding.UTF8.GetBytes(value.GetRawText()), out var owned, out var error))
            return error! with { Path = "/value" + error.Path };
        return UpdateData(snapshot, path, owned, "/path", cancellationToken);
    }


    /// <summary>Writes data through a binding in a collection occurrence's scope.</summary>
    /// <param name="surfaceId">The identifier of the live surface.</param>
    /// <param name="scope">The absolute pointer to the occurrence's data.</param>
    /// <param name="path">An absolute or relative pointer. An empty string or a dot selects the scope.</param>
    /// <param name="value">The replacement JSON value. Null deletes the target.</param>
    /// <param name="cancellationToken">Cancels processing before commit.</param>
    /// <returns>The rejection diagnostic, or null on success.</returns>
    public A2uiDiagnostic? WriteScopedData(string surfaceId, string scope, string path, JsonElement value,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (!SurfaceSnapshot.TryResolveScope(scope, path, out var absolutePath))
            return new("invalidDataPath", "/path", "The data model cannot be updated at this pointer.");

        return WriteData(surfaceId, absolutePath, value, cancellationToken);
    }

    /// <summary>Applies a surface operation and raises <see cref="Changed"/> after a successful commit.</summary>
    /// <param name="message">A decoded agent-to-renderer surface message.</param>
    /// <param name="cancellationToken">Cancels processing before the commit.</param>
    /// <returns>The rejection diagnostic, or null on success.</returns>
    /// <remarks>Subscriber exceptions propagate after the state commits. Reentrant writes are rejected.</remarks>
    public A2uiDiagnostic? Apply(WireMessage message, CancellationToken cancellationToken = default) =>
        Apply(message, graphValidationOverride: null, cancellationToken);

    /// <summary>Applies a surface operation using optional per-call graph rules.</summary>
    /// <param name="message">A decoded agent-to-renderer surface message.</param>
    /// <param name="graphValidationOverride">
    /// Graph rules for this call, in place of the session configuration. When supplied, each allowance the value
    /// omits defaults to strict. When <see langword="null"/>, the session rules apply.
    /// </param>
    /// <param name="cancellationToken">Cancels processing before the commit.</param>
    /// <returns>The rejection diagnostic, or null on success.</returns>
    /// <remarks>
    /// Per-call rules affect only this call. Progressive leaf caching applies when the override is
    /// <see cref="GraphValidationOptions.Progressive"/> or when no override is supplied and the session is progressive.
    /// </remarks>
    public A2uiDiagnostic? Apply(WireMessage message, GraphValidationOptions? graphValidationOverride,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (_notifying)
            return new("reentrantUpdate", "", "Complete the current notification before updating the session.");
        if (message.Direction != WireDirection.AgentToRenderer ||
            message.Kind is not ("createSurface" or "updateComponents" or "updateDataModel" or "deleteSurface"))
            return new("unsupportedMessage", "", "Expected a surface state message.");

        var payload = message.Payload;
        var id = payload.GetProperty("surfaceId").GetString()!;
        var kindPath = WireJson.Path("", message.Kind);
        var exists = _surfaces.TryGetValue(id, out var snapshot);
        var creating = message.Kind == "createSurface";
        if (!exists && message.Kind == "deleteSurface")
            return null;
        if (creating == exists)
            return new(creating ? "duplicateSurface" : "unknownSurface", kindPath + "/surfaceId",
                creating ? $"Surface '{id}' already exists." : $"Surface '{id}' does not exist.");

        var size = _surfaceBytes.GetValueOrDefault(id);
        if (creating)
        {
            if (_surfaces.Count >= MaxSurfaces)
                return new("surfaceLimit", kindPath + "/surfaceId", "The session exceeds the live surface limit.");
            var catalogId = payload.TryGetProperty("catalogId", out var catalog) ? catalog.GetString() : null;
            if (catalogId is not null && !_catalogs.TryGetDefinition(catalogId, out _))
                return new("unknownCatalog", kindPath + "/catalogId", $"Catalog not found: {catalogId}");
            var send = payload.TryGetProperty("sendDataModel", out var sendFlag) && sendFlag.GetBoolean();
            var data = payload.TryGetProperty("dataModel", out var inlineData) ? inlineData : EmptyDataModel;
            if (WireJson.ExceedsContainerDepth(data))
                return new("dataModelDepth", kindPath + "/dataModel", "Global recursion limit exceeded.");
            size = (long)EncodedSize(data) + Encoding.UTF8.GetByteCount(id) +
                (catalogId is null ? 0 : Encoding.UTF8.GetByteCount(catalogId));
            snapshot = new(id, catalogId, send, payload.TryGetProperty("dataModel", out _) ? Own(data) : EmptyDataModel,
                ImmutableDictionary<string, JsonElement>.Empty.WithComparers(StringComparer.Ordinal));
        }

        ComponentGraph.LeafValidation? leafValidation = null;
        var leafCacheStale = false;
        if (payload.TryGetProperty("components", out var updates))
        {
            var components = ((ImmutableDictionary<string, JsonElement>)snapshot!.Components).ToBuilder();
            var updatePaths = new Dictionary<string, string>(StringComparer.Ordinal);
            var index = 0;
            foreach (var component in updates.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var componentPath = kindPath + "/components/" + index++.ToString(CultureInfo.InvariantCulture);
                var componentId = component.GetProperty("id").GetString()!;
                if (!updatePaths.TryAdd(componentId, componentPath))
                    return new("duplicateComponent", componentPath + "/id", $"Duplicate component ID '{componentId}' in the update.");
                if (components.Count == _maxComponentsPerSurface && !components.ContainsKey(componentId))
                    return new("componentLimit", kindPath + "/components", "The surface exceeds the component definition limit.");
                if (_catalogs.ValidateComponent(component, snapshot.CatalogId) is { } problem)
                    return problem with { Path = componentPath + problem.Path };
                if (components.TryGetValue(componentId, out var previousComponent))
                    size -= EncodedSize(previousComponent);
                size += EncodedSize(component);
                components[componentId] = Own(component);
            }
            snapshot = snapshot with { Components = components.ToImmutable() };
            var graphValidation = graphValidationOverride ?? _graphValidation;
            var progressiveIncremental = graphValidationOverride is null
                ? _graphValidation == GraphValidationOptions.Progressive
                : graphValidationOverride == GraphValidationOptions.Progressive;
            // A call that is not progressive does not refresh the cached edges, so a later progressive call must not reuse them.
            leafCacheStale = !progressiveIncremental;
            if ((!progressiveIncremental || !_leafValidation.TryGetValue(id, out var previous) ||
                    !previous.CanApply(snapshot, _catalogs, updatePaths, cancellationToken)) &&
                ComponentGraph.Validate(snapshot, _catalogs, graphValidation, kindPath + "/components",
                    updatePaths, cancellationToken, progressiveIncremental ? result => leafValidation = result : null) is { } graphError)
                return graphError;
        }

        if (message.Kind == "updateDataModel")
        {
            var path = payload.TryGetProperty("path", out var pointer) ? pointer.GetString()! : "/";
            return UpdateData(snapshot!, path, payload.GetProperty("value"), kindPath + "/path", cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (message.Kind == "deleteSurface")
        {
            _retainedBytes -= _surfaceBytes[id];
            _surfaceBytes.Remove(id);
            _surfaces.Remove(id);
            _leafValidation.Remove(id);
            snapshot = null;
        }
        else
        {
            if (CheckCandidate(snapshot!, size, kindPath, cancellationToken) is { } rejection)
                return rejection;
            Store(snapshot!, size);
            if (leafValidation is not null)
                _leafValidation[id] = leafValidation;
            else if (leafCacheStale)
                _leafValidation.Remove(id);
        }

        Notify(new(message.Kind, id, snapshot));
        return null;
    }

    private A2uiDiagnostic? UpdateData(SurfaceSnapshot snapshot, string path, JsonElement value,
        string diagnosticPath, CancellationToken cancellationToken)
    {
        if (!DataPointer.TryParse(path, out var segments))
            return new("invalidDataPath", diagnosticPath, "The data model cannot be updated at this pointer.");
        if (segments.FirstOrDefault(segment => segment is "__proto__" or "constructor" or "prototype") is { } forbidden)
            return new("forbiddenPathKey", diagnosticPath, $"The path uses the forbidden key '{forbidden}'.");
        if (value.ValueKind != JsonValueKind.Null &&
            (segments.Length > WireJson.RecursionLimit + 1 || WireJson.ExceedsContainerDepth(value, segments.Length)))
            return new("dataModelDepth", diagnosticPath, "Global recursion limit exceeded.");
        if (!DataPointer.TryUpdate(snapshot.DataModel, segments, value, out var result))
            return new("invalidDataPath", diagnosticPath, "The data model cannot be updated at this pointer.");

        cancellationToken.ThrowIfCancellationRequested();
        if (snapshot.SendDataModel && result.ValueKind != JsonValueKind.Object)
            return new("invalidDataModelRoot", diagnosticPath, "A synchronised data model must have an object root.");
        var updated = snapshot with { DataModel = result };
        var size = _surfaceBytes[snapshot.Id] - EncodedSize(snapshot.DataModel) + EncodedSize(result);
        if (CheckCandidate(updated, size, diagnosticPath, cancellationToken) is { } rejection)
            return rejection;
        if (segments.Length == 0)
            updated = updated with { DataModel = Own(result) };
        Store(updated, size);
        Notify(new("updateDataModel", snapshot.Id, updated) { DataPath = path });
        return null;
    }

    private A2uiDiagnostic? CheckCandidate(SurfaceSnapshot candidate, long size, string path, CancellationToken cancellationToken)
    {
        if (_retainedBytes - _surfaceBytes.GetValueOrDefault(candidate.Id) + size > MaxRetainedBytes)
            return new("sessionStateLimit", path, "The session exceeds its retained JSON byte limit.");
        if (ValidateProjection is { } validators)
            foreach (Func<SurfaceSnapshot, CancellationToken, A2uiDiagnostic?> validate in validators.GetInvocationList())
                if (validate(candidate, cancellationToken) is { } problem)
                    return problem with { Path = path };
        return null;
    }

    private void Store(SurfaceSnapshot snapshot, long size)
    {
        _retainedBytes += size - _surfaceBytes.GetValueOrDefault(snapshot.Id);
        _surfaceBytes[snapshot.Id] = size;
        _surfaces[snapshot.Id] = snapshot;
    }

    private static int EncodedSize(JsonElement value) => Encoding.UTF8.GetByteCount(value.GetRawText());

    // An element from a wire envelope can otherwise keep the entire envelope alive.
    private static JsonElement Own(JsonElement value) => ProtocolSchemas.Parse(value.GetRawText());

    private void Notify(SurfaceChange change)
    {
        _notifying = true;
        try
        {
            Changed?.Invoke(change);
        }
        finally
        {
            _notifying = false;
        }
    }

    /// <summary>Releases live surface state and event subscribers.</summary>
    public void Dispose()
    {
        if (_notifying)
            throw new InvalidOperationException("Complete the current notification before disposing the session.");
        _disposed = true;
        _surfaces.Clear();
        _surfaceBytes.Clear();
        _retainedBytes = 0;
        ValidateProjection = null;
        _leafValidation.Clear();
        Changed = null;
    }
}
