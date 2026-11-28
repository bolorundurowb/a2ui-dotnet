using System.Text.Json.Nodes;

namespace A2UI.Agent.Builder;

/// <summary>
/// References a component that already exists on the target surface without emitting or renaming it.
/// </summary>
public sealed class ComponentRef : IComponentBuilderNode
{
    /// <summary>
    /// Initializes a reference to an existing surface component.
    /// </summary>
    /// <param name="id">The existing component identifier on the surface.</param>
    public ComponentRef(string id) => Id = id;

    /// <inheritdoc />
    public string ComponentType => string.Empty;

    /// <inheritdoc />
    public string? Id { get; set; }

    /// <inheritdoc />
    public JsonObject BuildWireObject(FlattenContext context, string componentId) =>
        throw new InvalidOperationException("ComponentRef is not emitted.");

    /// <inheritdoc />
    public void ScanChildren(FlattenContext context)
    {
    }
}