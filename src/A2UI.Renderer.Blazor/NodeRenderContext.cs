using A2UI.Core;
using Microsoft.AspNetCore.Components;

namespace A2UI.Renderer.Blazor;

/// <summary>Per-node rendering services passed to component implementations.</summary>
public readonly struct NodeRenderContext
{
    /// <summary>Creates the context for one node render pass.</summary>
  /// <param name="node">The resolved node.</param>
  /// <param name="state">The shared renderer state.</param>
  /// <param name="parentComponentType">The parent catalog type, when known.</param>
  /// <param name="onAction">Receives action messages produced by user input.</param>
  /// <param name="onError">Receives renderer errors from failed invocations.</param>
    public NodeRenderContext(
        ResolvedNode node,
        A2uiRendererState state,
        string? parentComponentType,
        EventCallback<ActionResult> onAction,
        EventCallback<RendererError> onError)
    {
        Node = node;
        State = state;
        ParentComponentType = parentComponentType;
        OnAction = onAction;
        OnError = onError;
    }

    /// <summary>The node being rendered.</summary>
    public ResolvedNode Node { get; }

    /// <summary>The shared renderer state.</summary>
    public A2uiRendererState State { get; }

    /// <summary>The parent catalog type, when known.</summary>
    public string? ParentComponentType { get; }

    /// <summary>Receives outbound <c>action</c> messages.</summary>
    public EventCallback<ActionResult> OnAction { get; }

    /// <summary>Receives renderer errors from failed invocations.</summary>
    public EventCallback<RendererError> OnError { get; }
}