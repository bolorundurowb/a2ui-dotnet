using System.Text.Json;

namespace A2UI.Core;

/// <summary>Tracks the mounted, headless component occurrences of one legacy A2UI surface.</summary>
/// <remarks>Use on the same serial execution context as the surface state.</remarks>
public sealed class LegacyNodeTracker : IDisposable
{
    private readonly LegacySurfaceState _state;
    private readonly string _surfaceId;
    private Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private bool _disposed;

    /// <summary>Projects the current surface and starts listening for committed changes.</summary>
    /// <param name="state">The legacy surface state.</param>
    /// <param name="surfaceId">The surface to observe.</param>
    public LegacyNodeTracker(LegacySurfaceState state, string surfaceId)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _surfaceId = surfaceId ?? throw new ArgumentNullException(nameof(surfaceId));
        Refresh();
        _state.SnapshotChanged += OnChanged;
    }

    /// <summary>Gets the mounted nodes in depth-first order.</summary>
    public IReadOnlyList<ResolvedNode> Nodes { get; private set; } = [];

    /// <summary>Raised when a previously mounted occurrence is removed or changes component type.</summary>
    public event Action<ResolvedNode>? NodeDestroyed;

    /// <summary>Raised when a retained node's properties or child references change.</summary>
    public event Action<ResolvedNode>? PropsChanged;

    /// <summary>Stops tracking the surface and releases mounted nodes.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _state.SnapshotChanged -= OnChanged;
        UpdateTree(null, null, null);
        NodeDestroyed = null;
        PropsChanged = null;
    }

    private void OnChanged(string id)
    {
        if (!_disposed && id == _surfaceId)
            Refresh();
    }

    private void Refresh()
    {
        if (!_state.TryGetSurface(_surfaceId, out var snapshot, out _))
        {
            UpdateTree(null, null, null);
            return;
        }
        var catalog = _state.GetSurfaceCatalog(snapshot!);
        var root = ComponentOccurrences.Resolve(snapshot!, catalog, SurfaceSession.DefaultMaxComponentsPerSurface);
        UpdateTree(snapshot, catalog, root);
    }

    private void UpdateTree(SurfaceSnapshot? snapshot, LegacyCatalog? catalog, ComponentOccurrence? root)
    {
        var next = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var ordered = new List<ResolvedNode>();
        var changes = new List<ResolvedNode>();
        if (root is not null)
            Mount(root);
        var removed = _entries.Values
            .Where(prior => !next.TryGetValue(prior.Node.InstanceId, out var surviving) || !ReferenceEquals(prior.Node, surviving.Node))
            .Select(prior => prior.Node).ToArray();
        _entries = next;
        Nodes = ordered.AsReadOnly();
        foreach (var node in removed)
            NodeDestroyed?.Invoke(node);
        foreach (var node in changes)
            PropsChanged?.Invoke(node);

        ResolvedNode Mount(ComponentOccurrence occurrence)
        {
            _entries.TryGetValue(occurrence.InstanceId, out var prior);
            var reusable = prior?.Node.ComponentType == occurrence.ComponentType;
            var node = reusable ? prior!.Node : new ResolvedNode(occurrence.InstanceId);
            ordered.Add(node);
            var children = occurrence.Children.Select(Mount).ToArray();
            var properties = new Dictionary<string, ResolvedProperty>(StringComparer.Ordinal);
            var actions = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in occurrence.Definition.EnumerateObject())
            {
                if (property.Name is "id" or "component")
                    continue;
                var prefix = WireJson.Path(occurrence.Position, property.Name);
                var positions = children.Where(child => child.Position == prefix || child.Position.StartsWith(prefix + "/", StringComparison.Ordinal))
                    .Select(child => child.Position).ToArray();
                var value = property.Value;
                if (positions.Length != 0)
                {
                    properties[property.Name] = new(value.ValueKind == JsonValueKind.String ? ResolvedPropertyKind.Child :
                        ResolvedPropertyKind.Children, null, false, null, positions);
                }
                else if (WireJson.IsObject(value) && value.TryGetProperty("path", out var binding) &&
                    binding.ValueKind == JsonValueKind.String && value.EnumerateObject().Count() == 1)
                {
                    var pointer = binding.GetString()!;
                    JsonElement? resolved = snapshot!.TryGetScopedData(occurrence.DataPath, pointer, out var data) ? data : null;
                    properties[property.Name] = new(ResolvedPropertyKind.Binding, resolved, true, pointer, []);
                }
                else if (WireJson.IsObject(value) && (value.TryGetProperty("event", out _) || value.TryGetProperty("functionCall", out _)))
                {
                    actions[property.Name] = value;
                    properties[property.Name] = new(ResolvedPropertyKind.Action, null, false, null, []);
                }
                else if (WireJson.IsObject(value) && value.TryGetProperty("call", out _))
                {
                    var error = LegacyExpressions.EvaluateBasicFunction(catalog!, snapshot!, occurrence.DataPath, value, out var result);
                    properties[property.Name] = new(ResolvedPropertyKind.Binding, error is null ? result : null, false, null, []);
                }
                else
                    properties[property.Name] = new(ResolvedPropertyKind.Value, value, false, null, []);
            }
            if (reusable && (!prior!.Children.SequenceEqual(children, ReferenceEqualityComparer.Instance) ||
                !SameProperties(node.Props, properties)))
                changes.Add(node);

            node.Position = occurrence.Position;
            node.ComponentId = occurrence.ComponentId;
            node.ComponentType = occurrence.ComponentType;
            node.DataPath = occurrence.DataPath;
            node.Props = properties;
            node.Actions = actions;
            next.Add(node.InstanceId, new(node, children));
            return node;
        }
    }

    private static bool SameProperties(IReadOnlyDictionary<string, ResolvedProperty> left,
        IReadOnlyDictionary<string, ResolvedProperty> right) => left.Count == right.Count && left.All(item =>
        right.TryGetValue(item.Key, out var next) && item.Value.Kind == next.Kind && item.Value.Writable == next.Writable &&
        item.Value.BindingPath == next.BindingPath && item.Value.Value?.GetRawText() == next.Value?.GetRawText() &&
        item.Value.ChildPositions.SequenceEqual(next.ChildPositions, StringComparer.Ordinal));

    private sealed record Entry(ResolvedNode Node, ResolvedNode[] Children);
}
