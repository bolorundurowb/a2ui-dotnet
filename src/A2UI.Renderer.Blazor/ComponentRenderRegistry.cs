using Microsoft.AspNetCore.Components.Rendering;

namespace A2UI.Renderer.Blazor;

/// <summary>Builds native views for catalog component types.</summary>
/// <param name="context">Per-node rendering services.</param>
/// <param name="builder">The render tree under construction.</param>
/// <param name="sequence">The next sequence number for render tree entries.</param>
public delegate void ComponentRenderer(NodeRenderContext context, RenderTreeBuilder builder, ref int sequence);

/// <summary>Maps catalog component type names to framework renderers.</summary>
public sealed class ComponentRenderRegistry
{
    private readonly Dictionary<string, ComponentRenderer> _renderers = new(StringComparer.Ordinal);

    /// <summary>Registers a renderer for one component type.</summary>
  /// <param name="componentType">The catalog component name, such as <c>Text</c>.</param>
  /// <param name="renderer">The builder that renders the node.</param>
  /// <returns>This registry for chaining.</returns>
    public ComponentRenderRegistry Register(string componentType, ComponentRenderer renderer)
    {
        ArgumentException.ThrowIfNullOrEmpty(componentType);
        ArgumentNullException.ThrowIfNull(renderer);
        _renderers[componentType] = renderer;
        return this;
    }

    /// <summary>Returns the renderer for a type, or null when none is registered.</summary>
  /// <param name="componentType">The catalog component name.</param>
    public ComponentRenderer? GetRenderer(string componentType) =>
        _renderers.TryGetValue(componentType, out var renderer) ? renderer : null;
}