using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Agent.Builder;
using A2UI.Agent.Builder.V10;
using A2UI.Agent.Builder.V10.Basic;
using Action = A2UI.Agent.Builder.V10.Action;

// Replays the declarative builder AST of the upstream suite through the public builder API.
internal static class FluentBuilderAst
{
    internal static object? Build(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => value.EnumerateArray().Select(Build).Cast<IComponentBuilderNode>().ToArray(),
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetDouble(out var number) ? number : value.GetDecimal(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null,
        JsonValueKind.Object => BuildObject(value),
        _ => throw new InvalidDataException("Unsupported AST node.")
    };

    internal static IReadOnlyList<JsonObject> RunCase(JsonElement test, bool legacy = false)
    {
        var root = Build(test.GetProperty("input"));
        var components = ComponentFlattener.FlattenComponentTree(root!,
            test.TryGetProperty("root_id", out var rootId) ? rootId.GetString() : null);
        string? catalogId = test.TryGetProperty("catalog_id", out var catalog) ? catalog.GetString() : null;
        IReadOnlyDictionary<string, object?>? dataModel = null;
        if (test.TryGetProperty("data_model", out var model) && model.ValueKind == JsonValueKind.Object)
        {
            dataModel = model.EnumerateObject().ToDictionary(
                entry => entry.Name,
                entry => Build(entry.Value),
                StringComparer.Ordinal);
        }

        var surfaceId = test.GetProperty("surface_id").GetString()!;
        return legacy ? A2UI.Agent.Builder.V091.BuilderEnvelopes.Build(surfaceId, components, catalogId, dataModel) :
            BuilderEnvelopes.Build(surfaceId, components, catalogId, dataModel);
    }

    private static object? BuildObject(JsonElement value)
    {
        if (value.TryGetProperty("$bind", out var binding))
            return new DataBinding(binding.GetString()!);
        if (value.TryGetProperty("$componentRef", out var reference))
            return new ComponentRef(reference.GetString()!);
        if (value.TryGetProperty("$dynamicChildList", out var dynamic))
        {
            var spec = dynamic;
            return new DynamicChildList(spec.GetProperty("path").GetString()!,
                (IComponentBuilderNode)Build(spec.GetProperty("template"))!);
        }

        if (value.TryGetProperty("$checkRule", out var rule))
        {
            var condition = (FunctionCall)BuildFunctionCall(rule.GetProperty("condition"))!;
            return new CheckRule(condition, rule.GetProperty("message").GetString()!);
        }

        if (value.TryGetProperty("$accessibility", out var accessibility))
        {
            return new AccessibilityAttributes
            {
                Label = Build(accessibility.GetProperty("label")),
                Description = accessibility.TryGetProperty("description", out var description) ? Build(description) : null
            };
        }

        if (value.TryGetProperty("$action", out var action))
            return BuildAction(action);

        if (value.TryGetProperty("call", out _))
            return BuildFunctionCall(value);

        if (value.TryGetProperty("component", out var type))
            return BuildComponent(type.GetString()!, value);

        return value.EnumerateObject().ToDictionary(
            entry => entry.Name,
            entry => Build(entry.Value),
            StringComparer.Ordinal);
    }

    private static Action BuildAction(JsonElement value)
    {
        if (value.TryGetProperty("$action", out var wrapped))
            value = wrapped;

        if (value.TryGetProperty("event", out var eventBranch))
        {
            if (eventBranch.ValueKind == JsonValueKind.String)
                return new Action(new ActionEvent(eventBranch.GetString()!));

            var context = eventBranch.TryGetProperty("context", out var map) && map.ValueKind == JsonValueKind.Object
                ? map.EnumerateObject().ToDictionary(entry => entry.Name, entry => Build(entry.Value), StringComparer.Ordinal)
                : null;
            return new Action(new ActionEvent(eventBranch.GetProperty("name").GetString()!, context));
        }

        if (value.TryGetProperty("functionCall", out var functionCall))
            return new Action((FunctionCall)BuildFunctionCall(functionCall)!);

        throw new InvalidDataException("Action requires an event or functionCall branch.");
    }

    private static FunctionCall BuildFunctionCall(JsonElement value)
    {
        var args = value.TryGetProperty("args", out var map) && map.ValueKind == JsonValueKind.Object
            ? map.EnumerateObject().ToDictionary(entry => entry.Name, entry => Build(entry.Value), StringComparer.Ordinal)
            : null;
        return new FunctionCall(value.GetProperty("call").GetString()!, args);
    }

    private static ComponentBuilderNode BuildComponent(string type, JsonElement value)
    {
        ComponentBuilderNode node = type switch
        {
            "Text" => new Text
            {
                TextValue = Build(value.GetProperty("text")),
                Variant = ReadString(value, "variant") ?? "body"
            },
            "Divider" => new Divider { Axis = ReadString(value, "axis") ?? "horizontal" },
            "Icon" => new Icon { Name = Build(value.GetProperty("name")) },
            "Button" => new Button
            {
                Child = BuildChild(value, "child"),
                Variant = ReadString(value, "variant") ?? "default",
                Action = value.TryGetProperty("action", out var action) ? BuildAction(action) : null
            },
            "TextField" => new TextField
            {
                Label = Build(value.GetProperty("label")),
                Value = Build(value.GetProperty("value")),
                Variant = ReadString(value, "variant") ?? "shortText"
            },
            "Card" => new Card { Child = BuildChild(value, "child") },
            "Column" => BuildColumn(value),
            "Row" => BuildRow(value),
            _ => throw new InvalidDataException($"Unknown component type {type}.")
        };
        node.Id = ReadString(value, "id");
        ApplyCommon(node, value);
        return node;
    }

    private static Column BuildColumn(JsonElement value)
    {
        if (value.TryGetProperty("children", out var childValue) && childValue.ValueKind == JsonValueKind.Object)
        {
            if (childValue.TryGetProperty("$dynamicChildList", out var dynamic))
                childValue = dynamic;
            if (childValue.TryGetProperty("path", out var path) && childValue.TryGetProperty("template", out var template))
            {
                return new Column
                {
                    DynamicChildren = new DynamicChildList(path.GetString()!,
                        (IComponentBuilderNode)Build(template)!)
                };
            }
        }

        return new Column
        {
            Children = value.TryGetProperty("children", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(item => (IComponentBuilderNode)Build(item)!).ToArray()
                : null
        };
    }

    private static Row BuildRow(JsonElement value) => new()
    {
        Id = ReadString(value, "id"),
        Children = value.TryGetProperty("children", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(item => (IComponentBuilderNode)Build(item)!).ToArray()
            : null
    };

    private static IComponentBuilderNode? BuildChild(JsonElement value, string name) =>
        value.TryGetProperty(name, out var child) ? (IComponentBuilderNode?)Build(child) : null;

    private static IReadOnlyList<CheckRule>? ReadChecks(JsonElement value)
    {
        if (!value.TryGetProperty("checks", out var checks) || checks.ValueKind != JsonValueKind.Array)
            return null;

        return checks.EnumerateArray().Select(item =>
        {
            if (item.TryGetProperty("$checkRule", out var rule))
                item = rule;
            return new CheckRule((FunctionCall)BuildFunctionCall(item.GetProperty("condition"))!, item.GetProperty("message").GetString()!);
        }).ToArray();
    }

    private static string? ReadString(JsonElement value, string name) =>
        value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() : null;

    private static void ApplyCommon(ComponentBuilderNode node, JsonElement value)
    {
        if (value.TryGetProperty("accessibility", out var accessibility))
        {
            if (accessibility.TryGetProperty("$accessibility", out var wrapped))
                accessibility = wrapped;
            node.Accessibility = new AccessibilityAttributes
            {
                Label = Build(accessibility.GetProperty("label")),
                Description = accessibility.TryGetProperty("description", out var description) ? Build(description) : null
            };
        }

        node.Checks = ReadChecks(value);
    }
}