namespace A2UI.Renderer.Blazor;

/// <summary>Ambient context for node views under an <see cref="A2uiSurface"/>.</summary>
/// <param name="State">The shared renderer state.</param>
/// <param name="Implementations">The component renderers.</param>
/// <param name="Fallbacks">Optional fallbacks for unresolved nodes.</param>
public sealed record A2uiRendererContext(
    A2uiRendererState State,
    ComponentRenderRegistry Implementations,
    A2uiFallbacks? Fallbacks);