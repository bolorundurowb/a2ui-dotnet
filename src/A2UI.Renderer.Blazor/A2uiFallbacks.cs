using Microsoft.AspNetCore.Components;

namespace A2UI.Renderer.Blazor;

/// <summary>Optional placeholders for nodes that cannot render yet or at all.</summary>
/// <param name="Pending">Renders while a component definition has not arrived.</param>
/// <param name="Error">Renders when a component type is unknown or cyclic.</param>
public sealed record A2uiFallbacks(
    Func<A2uiPendingInfo, RenderFragment?>? Pending = null,
    Func<A2uiErrorInfo, RenderFragment?>? Error = null);

/// <summary>Context for a pending fallback.</summary>
/// <param name="ComponentId">The component identifier that has not arrived.</param>
/// <param name="ParentComponentType">The parent type, when known.</param>
public sealed record A2uiPendingInfo(string ComponentId, string? ParentComponentType = null);

/// <summary>Context for an error fallback.</summary>
/// <param name="ComponentId">The component identifier that failed to render.</param>
/// <param name="ParentComponentType">The parent type, when known.</param>
/// <param name="Error">The error category.</param>
public sealed record A2uiErrorInfo(string ComponentId, A2uiFallbackError Error, string? ParentComponentType = null);

/// <summary>Describes why a node cannot render.</summary>
/// <param name="Type">The error kind, such as <c>unknown-type</c>.</param>
/// <param name="ComponentType">The declared type for an unknown component.</param>
public sealed record A2uiFallbackError(string Type, string? ComponentType = null);