using System.Text.Json;
using A2UI.Core;

namespace A2UI.Renderer.Blazor;

/// <summary>Helpers for reading <see cref="ResolvedNode"/> properties in component renderers.</summary>
public static class ResolvedNodeExtensions
{
    /// <summary>Returns the string value of a literal or binding property, or null when it has no data.</summary>
  /// <param name="node">The resolved node.</param>
  /// <param name="property">The property name.</param>
    public static string? GetString(this ResolvedNode node, string property)
    {
        if (!node.Props.TryGetValue(property, out var resolved))
            return null;
        return resolved.Value switch
        {
            { ValueKind: JsonValueKind.String } text => text.GetString(),
            { ValueKind: JsonValueKind.Number } number => number.GetRawText(),
            { ValueKind: JsonValueKind.True } => bool.TrueString,
            { ValueKind: JsonValueKind.False } => bool.FalseString,
            _ => null
        };
    }

    /// <summary>Returns the boolean value of a literal or binding property, or null when it has no data.</summary>
  /// <param name="node">The resolved node.</param>
  /// <param name="property">The property name.</param>
    public static bool? GetBoolean(this ResolvedNode node, string property)
    {
        if (!node.Props.TryGetValue(property, out var resolved) || resolved.Value is not { } value)
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(value.GetString(), out var parsed) ? parsed : null,
            JsonValueKind.Number => value.TryGetDouble(out var number) ? number != 0 : null,
            _ => null
        };
    }

    /// <summary>Returns the mounted child instance identifiers for a child or children property.</summary>
  /// <param name="node">The resolved node.</param>
  /// <param name="property">The property name.</param>
    public static IReadOnlyList<string> GetChildInstanceIds(this ResolvedNode node, string property)
    {
        if (!node.Props.TryGetValue(property, out var resolved))
            return [];
        return resolved.Kind is ResolvedPropertyKind.Child or ResolvedPropertyKind.Children
            ? resolved.ChildPositions
            : [];
    }

    /// <summary>Returns whether a binding property is writable.</summary>
  /// <param name="node">The resolved node.</param>
  /// <param name="property">The property name.</param>
    public static bool IsWritableBinding(this ResolvedNode node, string property) =>
        node.Props.TryGetValue(property, out var resolved) &&
        resolved.Kind == ResolvedPropertyKind.Binding && resolved.Writable;

    /// <summary>Returns whether the node exposes an action property with that name.</summary>
  /// <param name="node">The resolved node.</param>
  /// <param name="property">The property name.</param>
    public static bool HasAction(this ResolvedNode node, string property) =>
        node.Props.TryGetValue(property, out var resolved) && resolved.Kind == ResolvedPropertyKind.Action;
}