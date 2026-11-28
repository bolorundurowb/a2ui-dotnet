namespace A2UI.Agent.Builder;

/// <summary>
/// Allocates scoped component identifiers while avoiding collisions with reserved names.
/// </summary>
public sealed class IdAllocator
{
    private readonly string _scopePrefix;
    private readonly HashSet<string> _existing;
    private readonly Dictionary<string, int> _counters = new(StringComparer.Ordinal);

    /// <summary>
    /// Creates an allocator for a scoped component subtree.
    /// </summary>
    /// <param name="scopePrefix">The prefix applied to generated identifiers.</param>
    /// <param name="existingIds">Identifiers that must not be allocated.</param>
    public IdAllocator(string scopePrefix, ISet<string>? existingIds = null)
    {
        _scopePrefix = scopePrefix;
        _existing = existingIds is null ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>(existingIds, StringComparer.Ordinal);
    }

    /// <summary>
    /// Allocates or namespaces an identifier for a component.
    /// </summary>
    /// <param name="componentName">The catalog component type name.</param>
    /// <param name="preferredId">An author-supplied identifier, if any.</param>
    /// <returns>The wire identifier.</returns>
    public string Allocate(string componentName, string? preferredId)
    {
        if (preferredId is not null)
        {
            var namespaced = $"{_scopePrefix}__{preferredId}";
            _existing.Add(namespaced);
            return namespaced;
        }

        var prefix = componentName.ToLowerInvariant();
        while (true)
        {
            _counters.TryGetValue(prefix, out var count);
            count++;
            _counters[prefix] = count;
            var candidate = $"{_scopePrefix}__{prefix}_{count}";
            if (_existing.Add(candidate))
                return candidate;
        }
    }
}