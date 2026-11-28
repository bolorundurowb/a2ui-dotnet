using System.Text.Json.Nodes;
using DataBinding = A2UI.Agent.Builder.V10.DataBinding;
using FunctionCall = A2UI.Agent.Builder.V10.FunctionCall;

namespace A2UI.Agent.Builder;

/// <summary>
/// Serialises builder values to protocol v1.0 wire JSON.
/// </summary>
public static class WireJson
{
    /// <summary>
    /// Writes a dynamic value that may be a binding, function call, or primitive.
    /// </summary>
    /// <param name="value">The value to serialise.</param>
    /// <returns>The wire representation.</returns>
    public static JsonNode? Value(object? value) => value switch
    {
        null => null,
        DataBinding binding => binding.ToJson(),
        FunctionCall call => call.ToJson(),
        bool boolean => JsonValue.Create(boolean),
        string text => JsonValue.Create(text),
        int number => JsonValue.Create(number),
        long number => JsonValue.Create(number),
        double number => JsonValue.Create(number),
        float number => JsonValue.Create(number),
        decimal number => JsonValue.Create(number),
        JsonNode node => node.DeepClone(),
        IDictionary<string, object?> map => new JsonObject(map.ToDictionary(
            entry => entry.Key,
            entry => Value(entry.Value),
            StringComparer.Ordinal)),
        _ => throw new ArgumentException($"Unsupported wire value type {value.GetType().Name}.", nameof(value))
    };

    /// <summary>
    /// Writes an action union to wire JSON.
    /// </summary>
    /// <param name="action">The authored action.</param>
    /// <returns>The wire action object.</returns>
    public static JsonObject Action(V10.Action action)
    {
        if (action.Event is { } eventAction)
        {
            var payload = new JsonObject { ["name"] = eventAction.Name };
            if (eventAction.Context is { Count: > 0 } context)
                payload["context"] = new JsonObject(context.ToDictionary(entry => entry.Key, entry => Value(entry.Value), StringComparer.Ordinal));
            return new JsonObject { ["event"] = payload };
        }

        if (action.FunctionCall is { } functionCall)
            return new JsonObject { ["functionCall"] = functionCall.ToJson() };

        throw new InvalidOperationException("Action requires exactly one branch.");
    }

    /// <summary>
    /// Writes accessibility attributes to the v1.0 envelope key.
    /// </summary>
    /// <param name="attributes">The authored attributes.</param>
    /// <returns>The wire object.</returns>
    public static JsonObject Accessibility(V10.AccessibilityAttributes attributes) => new()
    {
        ["label"] = Value(attributes.Label),
        ["description"] = attributes.Description is null ? null : Value(attributes.Description)
    };

    /// <summary>
    /// Writes client-side check rules to the v1.0 envelope key.
    /// </summary>
    /// <param name="rules">The check rules.</param>
    /// <returns>The wire array.</returns>
    public static JsonArray Checks(IEnumerable<V10.CheckRule> rules) =>
        new(rules.Select(rule => new JsonObject
        {
            ["condition"] = rule.Condition.ToJson(),
            ["message"] = rule.Message
        }).ToArray());
}