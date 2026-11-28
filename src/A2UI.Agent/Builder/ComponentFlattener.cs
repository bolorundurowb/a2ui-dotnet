using System.Text.Json.Nodes;

namespace A2UI.Agent.Builder;

/// <summary>
/// Flattens hierarchical builder trees into the post-order component lists required by the wire protocol.
/// </summary>
public static class ComponentFlattener
{
    /// <summary>
    /// Flattens a single component tree or forest into wire component dictionaries.
    /// </summary>
    /// <param name="root">A root node, a forest of roots, or a reference to an existing surface component.</param>
    /// <param name="rootId">An optional anchor identifier used for macro namespacing.</param>
    /// <returns>The flattened component dictionaries in depth-first post-order.</returns>
    public static IReadOnlyList<JsonObject> FlattenComponentTree(object root, string? rootId = null)
    {
        if (root is ComponentRef)
            return [];

        if (root is IEnumerable<IComponentBuilderNode> forest && root is not IComponentBuilderNode)
        {
            var combined = new List<JsonObject>();
            var index = 0;
            foreach (var item in forest)
            {
                var scopedRoot = rootId is not null ? $"{rootId}_{index}" : null;
                combined.AddRange(FlattenComponentTree(item, scopedRoot));
                index++;
            }

            return combined;
        }

        if (root is not IComponentBuilderNode node)
            throw new ArgumentException("Root must be a component node, a forest, or a component reference.", nameof(root));

        var prefix = rootId ?? node.Id ?? "root";

        var scan = new FlattenContext(prefix, null, new HashSet<string>(StringComparer.Ordinal));
        EmitComponent(node, scan);
        var reserved = scan.Reserved;
        if (rootId is not null)
            reserved.Add(rootId);

        var emit = new FlattenContext(prefix, new IdAllocator(prefix, reserved), reserved);
        var resolvedRootId = rootId ?? node.Id ?? emit.Allocator!.Allocate(node.ComponentType, null);
        emit.Assigned[node] = resolvedRootId;
        var payload = node.BuildWireObject(emit, resolvedRootId);
        emit.Components.Add(payload);
        return emit.Components;
    }

    /// <summary>
    /// Resolves a child slot to its wire identifier, emitting its subtree when needed.
    /// </summary>
    /// <param name="child">The child node or reference.</param>
    /// <param name="context">The active flatten context.</param>
    /// <returns>The child identifier used by parent slots.</returns>
    public static string EmitChild(IComponentBuilderNode? child, FlattenContext context)
    {
        if (child is null)
            return string.Empty;

        if (child is ComponentRef reference)
            return reference.Id ?? string.Empty;

        if (context.Scanning)
        {
            if (!context.Visited.Add(child))
                return child.Id ?? string.Empty;

            if (child.Id is { } explicitId)
            {
                context.Reserved.Add(explicitId);
                context.Reserved.Add($"{context.Prefix}__{explicitId}");
            }

            child.ScanChildren(context);
            return child.Id ?? string.Empty;
        }

        if (context.Assigned.TryGetValue(child, out var existing))
            return existing;

        var allocated = child.Id is { } preferred
            ? context.Allocator!.Allocate(child.ComponentType, preferred)
            : context.Allocator!.Allocate(child.ComponentType, null);
        context.Assigned[child] = allocated;
        var payload = child.BuildWireObject(context, allocated);
        context.Components.Add(payload);
        return allocated;
    }

    private static void EmitComponent(IComponentBuilderNode node, FlattenContext context)
    {
        if (node is ComponentRef)
            return;

        if (!context.Visited.Add(node))
            return;

        if (node.Id is { } explicitId)
        {
            context.Reserved.Add(explicitId);
            context.Reserved.Add($"{context.Prefix}__{explicitId}");
        }

        node.ScanChildren(context);
    }
}