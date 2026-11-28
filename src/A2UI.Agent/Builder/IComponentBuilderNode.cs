using System.Text.Json.Nodes;

namespace A2UI.Agent.Builder;

/// <summary>
/// A node in a hierarchical component tree that can be flattened into wire component dictionaries.
/// </summary>
public interface IComponentBuilderNode
{
    /// <summary>
    /// Gets the wire component discriminator, such as <c>Text</c> or <c>Card</c>.
    /// </summary>
    string ComponentType { get; }

    /// <summary>
    /// Gets or sets an optional explicit component identifier.
    /// </summary>
    string? Id { get; set; }

    /// <summary>
    /// Builds the wire dictionary for this node after child subtrees have been emitted.
    /// </summary>
    /// <param name="context">The active flatten pass.</param>
    /// <param name="componentId">The resolved wire identifier for this node.</param>
    /// <returns>The component payload excluding surrounding list metadata.</returns>
    JsonObject BuildWireObject(FlattenContext context, string componentId);

    /// <summary>
    /// Visits child nodes during the reservation scan.
    /// </summary>
    /// <param name="context">The scan pass context.</param>
    void ScanChildren(FlattenContext context);
}