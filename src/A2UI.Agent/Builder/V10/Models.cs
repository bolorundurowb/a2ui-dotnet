using System.Text.Json.Nodes;

namespace A2UI.Agent.Builder.V10;

/// <summary>
/// A two-way binding to a data model path.
/// </summary>
/// <param name="Path">The binding path. A leading slash denotes an absolute path.</param>
public sealed record DataBinding(string Path)
{
    /// <summary>
    /// Serialises the binding to wire JSON.
    /// </summary>
    /// <returns>The wire object.</returns>
    public JsonObject ToJson() => new() { ["@path"] = Path };
}

/// <summary>
/// A renderer or agent function call embedded in component properties.
/// </summary>
public sealed class FunctionCall
{
    /// <summary>
    /// Initializes a function call.
    /// </summary>
    /// <param name="call">The function name.</param>
    /// <param name="args">Named arguments.</param>
    public FunctionCall(string call, IReadOnlyDictionary<string, object?>? args = null)
    {
        Call = call;
        Args = args ?? new Dictionary<string, object?>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets the function name.
    /// </summary>
    public string Call { get; }

    /// <summary>
    /// Gets the named arguments.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Args { get; }

    /// <summary>
    /// Serialises the function call to wire JSON.
    /// </summary>
    /// <returns>The wire object.</returns>
    public JsonObject ToJson()
    {
        var payload = new JsonObject { ["@call"] = Call };
        if (Args.Count > 0)
            payload["args"] = new JsonObject(Args.ToDictionary(entry => entry.Key, entry => WireJson.Value(entry.Value), StringComparer.Ordinal));
        return payload;
    }
}

/// <summary>
/// A server event dispatched through the action channel.
/// </summary>
public sealed class ActionEvent
{
    /// <summary>
    /// Initializes an action event.
    /// </summary>
    /// <param name="name">The event name.</param>
    /// <param name="context">Optional typed context values.</param>
    public ActionEvent(string name, IReadOnlyDictionary<string, object?>? context = null)
    {
        Name = name;
        Context = context;
    }

    /// <summary>
    /// Gets the event name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets optional context values.
    /// </summary>
    public IReadOnlyDictionary<string, object?>? Context { get; }
}

/// <summary>
/// Dispatches either a server event or a client function call, but not both.
/// </summary>
public sealed class Action
{
    /// <summary>
    /// Initializes an action from an event branch.
    /// </summary>
    /// <param name="eventAction">The event branch.</param>
    public Action(ActionEvent eventAction) => Event = eventAction;

    /// <summary>
    /// Initializes an action from a function-call branch.
    /// </summary>
    /// <param name="functionCall">The function-call branch.</param>
    public Action(FunctionCall functionCall) => FunctionCall = functionCall;

    /// <summary>
    /// Gets the event branch, if present.
    /// </summary>
    public ActionEvent? Event { get; }

    /// <summary>
    /// Gets the function-call branch, if present.
    /// </summary>
    public FunctionCall? FunctionCall { get; }
}

/// <summary>
/// Accessibility metadata carried on a component envelope.
/// </summary>
public sealed class AccessibilityAttributes
{
    /// <summary>
    /// Gets or sets the accessible label.
    /// </summary>
    public object? Label { get; init; }

    /// <summary>
    /// Gets or sets the accessible description.
    /// </summary>
    public object? Description { get; init; }
}

/// <summary>
/// A client-side validation rule attached to a checkable component.
/// </summary>
/// <param name="Condition">The condition that must hold.</param>
/// <param name="Message">The failure message shown to the user.</param>
public sealed record CheckRule(FunctionCall Condition, string Message);

/// <summary>
/// Repeats a template component for each value in a data model collection.
/// </summary>
public sealed class DynamicChildList
{
    /// <summary>
    /// Initializes a dynamic child list.
    /// </summary>
    /// <param name="path">The collection path, relative or absolute.</param>
    /// <param name="template">The template subtree.</param>
    public DynamicChildList(string path, IComponentBuilderNode template)
    {
        Path = path;
        Template = template;
    }

    /// <summary>
    /// Gets the collection path.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets the template component.
    /// </summary>
    public IComponentBuilderNode Template { get; }

    /// <summary>
    /// Serialises the dynamic child list after the template has been emitted.
    /// </summary>
    /// <param name="context">The active flatten context.</param>
    /// <returns>The wire children value.</returns>
    public JsonObject ToJson(FlattenContext context) => new()
    {
        ["path"] = Path,
        ["componentId"] = ComponentFlattener.EmitChild(Template, context)
    };
}

/// <summary>
/// Base class for protocol v1.0 component builders.
/// </summary>
public abstract class ComponentBuilderNode : IComponentBuilderNode
{
    /// <inheritdoc />
    public abstract string ComponentType { get; }

    /// <inheritdoc />
    public string? Id { get; set; }

    /// <summary>
    /// Gets or sets accessibility metadata carried on the <c>@accessibility</c> envelope.
    /// </summary>
    public AccessibilityAttributes? Accessibility { get; set; }

    /// <summary>
    /// Gets or sets client-side validation rules carried on the <c>@checks</c> envelope.
    /// </summary>
    public IReadOnlyList<CheckRule>? Checks { get; set; }

    /// <inheritdoc />
    public abstract JsonObject BuildWireObject(FlattenContext context, string componentId);

    /// <inheritdoc />
    public abstract void ScanChildren(FlattenContext context);

    /// <summary>
    /// Writes shared component envelope properties.
    /// </summary>
    /// <param name="payload">The object under construction.</param>
    protected void WriteEnvelope(JsonObject payload)
    {
        if (Accessibility is { } accessibility)
            payload["@accessibility"] = WireJson.Accessibility(accessibility);
        if (Checks is { Count: > 0 } checks)
            payload["@checks"] = WireJson.Checks(checks);
    }
}