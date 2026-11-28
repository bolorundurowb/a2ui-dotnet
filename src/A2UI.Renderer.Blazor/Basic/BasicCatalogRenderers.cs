using System.Text.Json;
using A2UI.Core;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace A2UI.Renderer.Blazor.Basic;

/// <summary>Registers Basic Catalog renderers for the pinned v1.0 catalog.</summary>
public static class BasicCatalogRenderers
{
    /// <summary>Creates a registry with the default Basic Catalog component renderers.</summary>
    public static ComponentRenderRegistry CreateRegistry() =>
        new ComponentRenderRegistry()
            .Register("Text", RenderText)
            .Register("Column", RenderColumn)
            .Register("Row", RenderRow)
            .Register("Button", RenderButton)
            .Register("TextField", RenderTextField)
            .Register("CheckBox", RenderCheckBox);

    private static void RenderText(NodeRenderContext context, RenderTreeBuilder builder, ref int sequence)
    {
        var text = context.Node.GetString("text");
        builder.OpenElement(sequence++, "p");
        AccessibilityAttributes.Apply(builder, ref sequence, context.Node);
        builder.AddContent(sequence++, text);
        builder.CloseElement();
    }

    private static void RenderColumn(NodeRenderContext context, RenderTreeBuilder builder, ref int sequence)
    {
        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class", "a2ui-column");
        AccessibilityAttributes.Apply(builder, ref sequence, context.Node);
        RenderChildren(context, builder, ref sequence, "children");
        builder.CloseElement();
    }

    private static void RenderRow(NodeRenderContext context, RenderTreeBuilder builder, ref int sequence)
    {
        builder.OpenElement(sequence++, "div");
        builder.AddAttribute(sequence++, "class", "a2ui-row");
        builder.AddAttribute(sequence++, "style", "display:flex;flex-direction:row;gap:0.5rem");
        AccessibilityAttributes.Apply(builder, ref sequence, context.Node);
        RenderChildren(context, builder, ref sequence, "children");
        builder.CloseElement();
    }

    private static void RenderButton(NodeRenderContext context, RenderTreeBuilder builder, ref int sequence)
    {
        var buttonNode = context.Node;
        var invokeContext = context;
        builder.OpenElement(sequence++, "button");
        builder.AddAttribute(sequence++, "type", "button");
        builder.AddAttribute(sequence++, "class", "a2ui-button");
        AccessibilityAttributes.Apply(builder, ref sequence, buttonNode);

        if (!buttonNode.IsValid)
            builder.AddAttribute(sequence++, "disabled", true);

        if (buttonNode.HasAction("action"))
        {
            builder.AddAttribute(sequence++, "onclick",
                EventCallback.Factory.Create(invokeContext.State, () => InvokeAction(invokeContext, "action")));
        }

        var childIds = buttonNode.GetChildInstanceIds("child");
        if (childIds.Count > 0)
            builder.AddContent(sequence++, ChildContent(context, childIds[0]));
        else
            builder.AddContent(sequence++, buttonNode.GetString("label"));

        if (buttonNode.ValidationErrors.Count > 0)
        {
            builder.OpenElement(sequence++, "span");
            builder.AddAttribute(sequence++, "class", "a2ui-validation-error");
            builder.AddAttribute(sequence++, "role", "alert");
            builder.AddContent(sequence++, string.Join(' ', buttonNode.ValidationErrors));
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static void RenderTextField(NodeRenderContext context, RenderTreeBuilder builder, ref int sequence)
    {
        var fieldNode = context.Node;
        var resolver = context.State.Resolver;
        var value = fieldNode.GetString("value") ?? "";
        builder.OpenElement(sequence++, "label");
        builder.AddAttribute(sequence++, "class", "a2ui-textfield");
        AccessibilityAttributes.Apply(builder, ref sequence, fieldNode);

        var label = fieldNode.GetString("label");
        if (!string.IsNullOrEmpty(label))
        {
            builder.OpenElement(sequence++, "span");
            builder.AddContent(sequence++, label);
            builder.CloseElement();
        }

        builder.OpenElement(sequence++, "input");
        builder.AddAttribute(sequence++, "type", "text");
        builder.AddAttribute(sequence++, "value", value);
        var placeholder = fieldNode.GetString("placeholder");
        if (!string.IsNullOrEmpty(placeholder))
            builder.AddAttribute(sequence++, "placeholder", placeholder);
        builder.AddAttribute(sequence++, "onchange",
            EventCallback.Factory.Create<string>(context.State, newValue =>
            {
                if (!fieldNode.IsWritableBinding("value"))
                    return;
                var element = ToJsonString(newValue ?? "");
                _ = resolver.Write(fieldNode, "value", element);
            }));
        if (!fieldNode.IsValid)
            builder.AddAttribute(sequence++, "aria-invalid", "true");
        builder.CloseElement();

        if (fieldNode.ValidationErrors.Count > 0)
        {
            builder.OpenElement(sequence++, "span");
            builder.AddAttribute(sequence++, "class", "a2ui-validation-error");
            builder.AddAttribute(sequence++, "role", "alert");
            builder.AddContent(sequence++, string.Join(' ', fieldNode.ValidationErrors));
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static void RenderCheckBox(NodeRenderContext context, RenderTreeBuilder builder, ref int sequence)
    {
        var boxNode = context.Node;
        var resolver = context.State.Resolver;
        var isChecked = boxNode.GetBoolean("value") == true;
        builder.OpenElement(sequence++, "label");
        builder.AddAttribute(sequence++, "class", "a2ui-checkbox");
        AccessibilityAttributes.Apply(builder, ref sequence, boxNode);

        builder.OpenElement(sequence++, "input");
        builder.AddAttribute(sequence++, "type", "checkbox");
        builder.AddAttribute(sequence++, "checked", isChecked);
        builder.AddAttribute(sequence++, "onchange",
            EventCallback.Factory.Create<ChangeEventArgs>(context.State, args =>
            {
                if (!boxNode.IsWritableBinding("value"))
                    return;
                var selected = args.Value is bool boolean && boolean;
                _ = resolver.Write(boxNode, "value", ToJsonBool(selected));
            }));
        builder.CloseElement();

        var label = boxNode.GetString("label");
        if (!string.IsNullOrEmpty(label))
        {
            builder.OpenElement(sequence++, "span");
            builder.AddContent(sequence++, label);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static void RenderChildren(NodeRenderContext context, RenderTreeBuilder builder, ref int sequence,
        string property)
    {
        foreach (var childId in context.Node.GetChildInstanceIds(property))
            builder.AddContent(sequence++, ChildContent(context, childId));
    }

    private static RenderFragment ChildContent(NodeRenderContext context, string instanceId)
    {
        var parentType = context.Node.ComponentType;
        var onAction = context.OnAction;
        var onError = context.OnError;
        return builder =>
        {
            builder.OpenComponent<A2uiNodeView>(0);
            builder.AddAttribute(1, nameof(A2uiNodeView.InstanceId), instanceId);
            builder.AddAttribute(2, nameof(A2uiNodeView.ParentComponentType), parentType);
            builder.AddAttribute(3, nameof(A2uiNodeView.OnAction), onAction);
            builder.AddAttribute(4, nameof(A2uiNodeView.OnError), onError);
            builder.SetKey(instanceId);
            builder.CloseComponent();
        };
    }

    private static void InvokeAction(NodeRenderContext context, string property)
    {
        var result = context.State.Resolver.Invoke(context.Node, property, userInitiated: true);
        if (result.Error is { } error)
            _ = context.OnError.InvokeAsync(error);
        else if (result.Message is not null)
            _ = context.OnAction.InvokeAsync(result);
    }

    private static JsonElement ToJsonString(string value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            writer.WriteStringValue(value);
        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.Clone();
    }

    private static JsonElement ToJsonBool(bool value) =>
        JsonDocument.Parse(value ? "true" : "false").RootElement.Clone();
}