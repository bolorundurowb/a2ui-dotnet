using System.Text.Json.Nodes;

namespace A2UI.Agent.Builder;

/// <summary>
/// Mutable state shared during a flatten pass.
/// </summary>
public sealed class FlattenContext
{
    /// <summary>
    /// Creates a flatten context.
    /// </summary>
    /// <param name="prefix">The scope prefix for generated identifiers.</param>
    /// <param name="allocator">The active allocator, or <see langword="null" /> during the reservation scan.</param>
    /// <param name="reserved">Identifiers reserved by the reservation scan.</param>
    public FlattenContext(string prefix, IdAllocator? allocator, ISet<string> reserved)
    {
        Prefix = prefix;
        Allocator = allocator;
        Reserved = reserved;
    }

    /// <summary>
    /// Gets the scope prefix for this flatten operation.
    /// </summary>
    public string Prefix { get; }

    /// <summary>
    /// Gets the active identifier allocator.
    /// </summary>
    public IdAllocator? Allocator { get; }

    /// <summary>
    /// Gets reserved identifier names.
    /// </summary>
    public ISet<string> Reserved { get; }

    /// <summary>
    /// Gets whether this context is reserving identifiers rather than emitting output.
    /// </summary>
    public bool Scanning => Allocator is null;

    /// <summary>
    /// Gets the emitted component payloads in post-order.
    /// </summary>
    public List<JsonObject> Components { get; } = [];

    /// <summary>
    /// Gets the visited nodes during a pass.
    /// </summary>
    public HashSet<IComponentBuilderNode> Visited { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Gets the wire identifier assigned to each component instance.
    /// </summary>
    public Dictionary<IComponentBuilderNode, string> Assigned { get; } = new(ReferenceEqualityComparer.Instance);
}