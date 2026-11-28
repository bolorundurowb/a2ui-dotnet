using System.Text.Json.Nodes;

namespace A2UI.Agent.Builder.V10.Basic;

/// <summary>
/// Type-safe builders for the v1.0 Basic Catalog components used by the conformance suite.
/// </summary>
public sealed class Text : ComponentBuilderNode
{
    /// <inheritdoc />
    public override string ComponentType => "Text";

    /// <summary>
    /// Gets or sets the text value or binding.
    /// </summary>
    public object? TextValue { get; set; }

    /// <summary>
    /// Gets or sets the text variant.
    /// </summary>
    public string Variant { get; set; } = "body";

    /// <inheritdoc />
    public override void ScanChildren(FlattenContext context)
    {
    }

    /// <inheritdoc />
    public override JsonObject BuildWireObject(FlattenContext context, string componentId)
    {
        var payload = new JsonObject
        {
            ["component"] = ComponentType,
            ["id"] = componentId,
            ["text"] = WireJson.Value(TextValue),
            ["variant"] = Variant
        };
        WriteEnvelope(payload);
        return payload;
    }
}

/// <summary>
/// A Basic Catalog divider.
/// </summary>
public sealed class Divider : ComponentBuilderNode
{
    /// <inheritdoc />
    public override string ComponentType => "Divider";

    /// <summary>
    /// Gets or sets the divider axis.
    /// </summary>
    public string Axis { get; set; } = "horizontal";

    /// <inheritdoc />
    public override void ScanChildren(FlattenContext context)
    {
    }

    /// <inheritdoc />
    public override JsonObject BuildWireObject(FlattenContext context, string componentId)
    {
        var payload = new JsonObject
        {
            ["component"] = ComponentType,
            ["id"] = componentId,
            ["axis"] = Axis
        };
        WriteEnvelope(payload);
        return payload;
    }
}

/// <summary>
/// A Basic Catalog icon.
/// </summary>
public sealed class Icon : ComponentBuilderNode
{
    /// <inheritdoc />
    public override string ComponentType => "Icon";

    /// <summary>
    /// Gets or sets the icon name.
    /// </summary>
    public object? Name { get; set; }

    /// <inheritdoc />
    public override void ScanChildren(FlattenContext context)
    {
    }

    /// <inheritdoc />
    public override JsonObject BuildWireObject(FlattenContext context, string componentId)
    {
        var payload = new JsonObject
        {
            ["component"] = ComponentType,
            ["id"] = componentId,
            ["name"] = WireJson.Value(Name)
        };
        WriteEnvelope(payload);
        return payload;
    }
}

/// <summary>
/// A Basic Catalog button.
/// </summary>
public sealed class Button : ComponentBuilderNode
{
    /// <inheritdoc />
    public override string ComponentType => "Button";

    /// <summary>
    /// Gets or sets the child component.
    /// </summary>
    public IComponentBuilderNode? Child { get; set; }

    /// <summary>
    /// Gets or sets the button variant.
    /// </summary>
    public string Variant { get; set; } = "default";

    /// <summary>
    /// Gets or sets the interaction handler.
    /// </summary>
    public Action? Action { get; set; }

    /// <inheritdoc />
    public override void ScanChildren(FlattenContext context)
    {
        if (Child is not null)
            ComponentFlattener.EmitChild(Child, context);
    }

    /// <inheritdoc />
    public override JsonObject BuildWireObject(FlattenContext context, string componentId)
    {
        var payload = new JsonObject
        {
            ["component"] = ComponentType,
            ["id"] = componentId,
            ["child"] = ComponentFlattener.EmitChild(Child, context),
            ["variant"] = Variant,
            ["action"] = Action is null ? null : WireJson.Action(Action)
        };
        WriteEnvelope(payload);
        return payload;
    }
}

/// <summary>
/// A Basic Catalog text field.
/// </summary>
public sealed class TextField : ComponentBuilderNode
{
    /// <inheritdoc />
    public override string ComponentType => "TextField";

    /// <summary>
    /// Gets or sets the field label.
    /// </summary>
    public object? Label { get; set; }

    /// <summary>
    /// Gets or sets the field value or binding.
    /// </summary>
    public object? Value { get; set; }

    /// <summary>
    /// Gets or sets the field variant.
    /// </summary>
    public string Variant { get; set; } = "shortText";

    /// <inheritdoc />
    public override void ScanChildren(FlattenContext context)
    {
    }

    /// <inheritdoc />
    public override JsonObject BuildWireObject(FlattenContext context, string componentId)
    {
        var payload = new JsonObject
        {
            ["component"] = ComponentType,
            ["id"] = componentId,
            ["label"] = WireJson.Value(Label),
            ["value"] = WireJson.Value(Value),
            ["variant"] = Variant
        };
        WriteEnvelope(payload);
        return payload;
    }
}

/// <summary>
/// A Basic Catalog card.
/// </summary>
public sealed class Card : ComponentBuilderNode
{
    /// <inheritdoc />
    public override string ComponentType => "Card";

    /// <summary>
    /// Gets or sets the child component.
    /// </summary>
    public IComponentBuilderNode? Child { get; set; }

    /// <inheritdoc />
    public override void ScanChildren(FlattenContext context)
    {
        if (Child is not null)
            ComponentFlattener.EmitChild(Child, context);
    }

    /// <inheritdoc />
    public override JsonObject BuildWireObject(FlattenContext context, string componentId)
    {
        var payload = new JsonObject
        {
            ["component"] = ComponentType,
            ["id"] = componentId,
            ["child"] = ComponentFlattener.EmitChild(Child, context)
        };
        WriteEnvelope(payload);
        return payload;
    }
}

/// <summary>
/// A Basic Catalog column layout.
/// </summary>
public sealed class Column : ComponentBuilderNode
{
    /// <inheritdoc />
    public override string ComponentType => "Column";

    /// <summary>
    /// Gets or sets static child components.
    /// </summary>
    public IReadOnlyList<IComponentBuilderNode>? Children { get; set; }

    /// <summary>
    /// Gets or sets a dynamic child list.
    /// </summary>
    public DynamicChildList? DynamicChildren { get; set; }

    /// <summary>
    /// Gets or sets the main-axis justification.
    /// </summary>
    public string Justify { get; set; } = "start";

    /// <summary>
    /// Gets or sets the cross-axis alignment.
    /// </summary>
    public string Align { get; set; } = "stretch";

    /// <inheritdoc />
    public override void ScanChildren(FlattenContext context)
    {
        if (DynamicChildren is { } dynamic)
            ComponentFlattener.EmitChild(dynamic.Template, context);
        else if (Children is not null)
        {
            foreach (var child in Children)
                ComponentFlattener.EmitChild(child, context);
        }
    }

    /// <inheritdoc />
    public override JsonObject BuildWireObject(FlattenContext context, string componentId)
    {
        JsonNode? children = DynamicChildren is { } dynamic
            ? dynamic.ToJson(context)
            : Children is { Count: > 0 } list
                ? new JsonArray(list.Select(child => JsonValue.Create(ComponentFlattener.EmitChild(child, context))).ToArray())
                : null;

        var payload = new JsonObject
        {
            ["component"] = ComponentType,
            ["id"] = componentId,
            ["children"] = children,
            ["justify"] = Justify,
            ["align"] = Align
        };
        WriteEnvelope(payload);
        return payload;
    }
}

/// <summary>
/// A Basic Catalog row layout.
/// </summary>
public sealed class Row : ComponentBuilderNode
{
    /// <inheritdoc />
    public override string ComponentType => "Row";

    /// <summary>
    /// Gets or sets child components.
    /// </summary>
    public IReadOnlyList<IComponentBuilderNode>? Children { get; set; }

    /// <summary>
    /// Gets or sets the main-axis justification.
    /// </summary>
    public string Justify { get; set; } = "start";

    /// <summary>
    /// Gets or sets the cross-axis alignment.
    /// </summary>
    public string Align { get; set; } = "stretch";

    /// <inheritdoc />
    public override void ScanChildren(FlattenContext context)
    {
        if (Children is not null)
        {
            foreach (var child in Children)
                ComponentFlattener.EmitChild(child, context);
        }
    }

    /// <inheritdoc />
    public override JsonObject BuildWireObject(FlattenContext context, string componentId)
    {
        var payload = new JsonObject
        {
            ["component"] = ComponentType,
            ["id"] = componentId,
            ["children"] = Children is { Count: > 0 } list
                ? new JsonArray(list.Select(child => JsonValue.Create(ComponentFlattener.EmitChild(child, context))).ToArray())
                : null,
            ["justify"] = Justify,
            ["align"] = Align
        };
        WriteEnvelope(payload);
        return payload;
    }
}