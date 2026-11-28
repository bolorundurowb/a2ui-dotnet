using A2UI.Core;

namespace A2UI.Renderer.Blazor;

/// <summary>Owns a <see cref="NodeResolver"/> for one surface and notifies Blazor views when nodes change.</summary>
public sealed class A2uiRendererState : IDisposable
{
    private readonly Dictionary<string, HashSet<Action>> _listeners = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private bool _disposed;

    /// <summary>Creates renderer state for one surface.</summary>
  /// <param name="session">The session that owns the surface.</param>
  /// <param name="catalogs">The catalog registry.</param>
  /// <param name="surfaceId">The surface identifier.</param>
  /// <param name="functions">An optional function evaluator for local calls.</param>
    public A2uiRendererState(SurfaceSession session, CatalogRegistry catalogs, string surfaceId,
        FunctionEvaluator? functions = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(catalogs);
        ArgumentException.ThrowIfNullOrEmpty(surfaceId);
        Session = session;
        Catalogs = catalogs;
        SurfaceId = surfaceId;
        Resolver = functions is null
            ? new NodeResolver(session, catalogs, surfaceId)
            : new NodeResolver(session, catalogs, surfaceId, functions);
        Resolver.PropsChanged += OnNodeChanged;
        Resolver.MetadataChanged += OnNodeChanged;
        Resolver.AccessibilityChanged += OnNodeChanged;
        Resolver.NodeCreated += OnNodeChanged;
    }

    /// <summary>The session that owns the surface.</summary>
    public SurfaceSession Session { get; }

    /// <summary>The catalog registry.</summary>
    public CatalogRegistry Catalogs { get; }

    /// <summary>The surface identifier.</summary>
    public string SurfaceId { get; }

    /// <summary>The resolver that projects the mounted tree.</summary>
    public NodeResolver Resolver { get; }

    /// <summary>Raised when any node changes and the whole surface should refresh.</summary>
    public event Action? Changed;

    /// <summary>Returns the mounted node with the given occurrence identifier, or null when it is not mounted.</summary>
  /// <param name="instanceId">The occurrence identifier.</param>
    public ResolvedNode? GetNode(string instanceId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (var node in Resolver.Nodes)
        {
            if (node.InstanceId == instanceId)
                return node;
        }

        return null;
    }

    /// <summary>Returns the root occurrence, or null when the surface has no mounted root.</summary>
    public ResolvedNode? GetRootNode()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (var node in Resolver.Nodes)
        {
            if (node.ComponentId == "root")
                return node;
        }

        return null;
    }

    /// <summary>Registers a callback for updates to one occurrence.</summary>
  /// <param name="instanceId">The occurrence identifier.</param>
  /// <param name="listener">The callback.</param>
  /// <returns>A disposable that removes the listener.</returns>
    public IDisposable Subscribe(string instanceId, Action listener)
    {
        ArgumentException.ThrowIfNullOrEmpty(instanceId);
        ArgumentNullException.ThrowIfNull(listener);
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_gate)
        {
            if (!_listeners.TryGetValue(instanceId, out var set))
            {
                set = new HashSet<Action>();
                _listeners[instanceId] = set;
            }

            set.Add(listener);
        }

        return new Subscription(this, instanceId, listener);
    }

    /// <summary>Disposes the resolver and clears listeners.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Resolver.PropsChanged -= OnNodeChanged;
        Resolver.MetadataChanged -= OnNodeChanged;
        Resolver.AccessibilityChanged -= OnNodeChanged;
        Resolver.NodeCreated -= OnNodeChanged;
        Resolver.Dispose();
        lock (_gate)
            _listeners.Clear();
    }

    private void OnNodeChanged(ResolvedNode node)
    {
        Notify(node.InstanceId);
        Changed?.Invoke();
    }

    private void Notify(string instanceId)
    {
        Action[] instanceListeners;
        Action[] global;
        lock (_gate)
        {
            instanceListeners = _listeners.TryGetValue(instanceId, out var set)
                ? set.ToArray()
                : [];
            global = Changed is { } changed ? [changed] : [];
        }

        foreach (var listener in instanceListeners)
            listener();
        foreach (var listener in global)
            listener();
    }

    private void Unsubscribe(string instanceId, Action listener)
    {
        lock (_gate)
        {
            if (_listeners.TryGetValue(instanceId, out var set))
            {
                set.Remove(listener);
                if (set.Count == 0)
                    _listeners.Remove(instanceId);
            }
        }
    }

    private sealed class Subscription(A2uiRendererState owner, string instanceId, Action listener) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            owner.Unsubscribe(instanceId, listener);
        }
    }
}