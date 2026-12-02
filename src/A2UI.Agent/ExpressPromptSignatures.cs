using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>Catalog signature rendering for Express prompts.</summary>
internal static partial class ExpressPromptSignatures
{
    internal static string CatalogSection(CatalogHelper helper, CatalogRegistry catalogs, string catalogId, JsonElement definition) =>
        CatalogSection(helper, CatalogInstructions(helper, catalogs, catalogId, definition));

    internal static string CatalogSection(CatalogHelper helper, string instructions = "")
    {
        var components = ComponentSignatures(helper);
        var functions = FunctionSignatures(helper, helper.Functions.Keys.Order(StringComparer.Ordinal));
        return
            $"""
            ## Positional Component Signatures

            Use these exact positional signatures to instantiate components. Do not output property keys:
            {components}

            ## Positional Function Signatures

            Use these exact positional signatures to instantiate check rules or logic functions:
            {functions}{instructions}
            """;
    }

    internal static string SystemFunctions(bool v10)
    {
        if (!v10)
            return string.Empty;
        var helper = new CatalogHelper("protocol", JsonDocument.Parse("""{"components":{},"functions":{}}""").RootElement);
        var names = CatalogHelper.SystemFunctionNames;
        if (names.Count == 0)
            return string.Empty;
        var sigs = FunctionSignatures(helper, names);
        return
            $"""
            ## System Functions

            These functions are defined by the A2UI protocol, not by a catalog. Call them by their `@` name, like any function, and never add a `catalogId` to them:
            {sigs}
            """;
    }

    internal static string MultiCatalogRules(IReadOnlyDictionary<string, CatalogHelper> helpers)
    {
        var catalogIds = helpers.Keys.ToList();
        var exampleId = catalogIds[^1];
        var listing = string.Join("\n", catalogIds.Select(id => $"- `{id}`"));
        var lines = new List<string>
        {
            "## Multiple Catalogs",
            string.Empty,
            "Several component catalogs are active. Each is identified by its catalog ID, and the signatures below are grouped by catalog:",
            listing,
            string.Empty,
            "16. A surface has no catalog of its own: do not name a catalog on a `surface` line. Each component and function call, including checks, actions, nested function calls and inline child components, is found by its name in whichever catalog defines it.",
            string.Empty,
            "17. When several catalogs define the same component or function name, you MUST say which one you mean: add a `catalogId` keyword argument to the component or function call, or a `{catalogId: ...}` argument to a check. Do not add `catalogId` to any other name:",
            $"widget = ComponentName(..., catalogId=\"{exampleId}\")",
            $"action = functionName(..., catalogId=\"{exampleId}\")",
            $"?checkName(..., {{catalogId: \"{exampleId}\"}})"
        };

        var shared = new List<string>();
        foreach (var kind in new[] { ("component", "Component"), ("function", "Function") })
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var helper in helpers.Values)
                foreach (var name in kind.Item1 == "component" ? helper.Components.Keys : helper.Functions.Keys)
                    names.Add(name);
            foreach (var name in names.Order(StringComparer.Ordinal))
            {
                var defining = CatalogsDefining(helpers, kind.Item1, name);
                if (defining.Count > 1)
                {
                    var ids = string.Join(", ", defining.Select(id => $"`{id}`"));
                    shared.Add($"- {kind.Item2} `{name}`: {ids}");
                }
            }
        }

        if (shared.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("These names are defined in several catalogs and need a `catalogId`:");
            lines.AddRange(shared);
        }

        return string.Join('\n', lines);
    }

    internal static string? ExampleRootComponent(IReadOnlyDictionary<string, CatalogHelper> helpers)
    {
        foreach (var helper in helpers.Values)
        {
            if (helper.Components.ContainsKey("Card") && HasSingleChildReference(helper, "Card"))
                return "Card";
        }

        foreach (var helper in helpers.Values)
        {
            foreach (var name in helper.Components.Keys.Order(StringComparer.Ordinal))
                if (HasSingleChildReference(helper, name))
                    return name;
        }

        foreach (var helper in helpers.Values)
        {
            var first = helper.Components.Keys.Order(StringComparer.Ordinal).FirstOrDefault();
            if (first is not null)
                return first;
        }

        return null;
    }

    private static List<string> CatalogsDefining(IReadOnlyDictionary<string, CatalogHelper> helpers, string kind, string name) =>
        helpers.Where(pair => (kind == "component" ? pair.Value.Components.ContainsKey(name) : pair.Value.Functions.ContainsKey(name)
            || (kind == "function" && CatalogHelper.IsSystemFunction(name))))
            .Select(pair => pair.Key).ToList();

    private static bool HasSingleChildReference(CatalogHelper helper, string component)
    {
        foreach (var property in helper.GetComponentProperties(component))
        {
            var type = helper.GetPropertyType(component, property);
            if (type is "Child" or "ChildList")
                return true;
        }

        return false;
    }

    private static string ComponentSignatures(CatalogHelper helper)
    {
        var signatures = new StringBuilder();
        foreach (var name in helper.Components.Keys.Order(StringComparer.Ordinal))
        {
            var props = helper.GetComponentProperties(name);
            var reqs = helper.GetComponentRequired(name).ToHashSet(StringComparer.Ordinal);
            var labels = props.Select(p => FormatArgLabel(helper, name, p, reqs.Contains(p))).ToList();
            var sig = $"• {name}({string.Join(", ", labels)})";
            var description = GetDescription(helper.Components.Get(name));
            if (description is not null)
                sig += $"\n  - Description: {description.Replace("\n", "\n  ", StringComparison.Ordinal)}";
            foreach (var property in props)
            {
                var detail = PropertyDetail(helper, name, property);
                if (detail is not null)
                    sig += "\n" + detail;
            }

            signatures.AppendLine(sig);
        }

        return signatures.ToString().TrimEnd();
    }

    private static string FunctionSignatures(CatalogHelper helper, IEnumerable<string> names)
    {
        var signatures = new StringBuilder();
        foreach (var name in names)
        {
            var props = helper.GetFunctionProperties(name);
            var reqs = helper.GetFunctionRequired(name).ToHashSet(StringComparer.Ordinal);
            var labels = props.Select(p => p + (reqs.Contains(p) ? string.Empty : "?")).ToList();
            var sig = $"• {name}({string.Join(", ", labels)})";
            var description = GetFunctionDescription(helper, name);
            if (description is not null)
                sig += $"\n  - Description: {description.Replace("\n", "\n  ", StringComparison.Ordinal)}";
            foreach (var property in props)
            {
                var argSchema = helper.GetFunctionPropertySchema(name, property);
                var argDesc = argSchema?.Get("description") as string;
                if (argDesc is not null)
                    sig += $"\n  - {property}: {argDesc}";
            }

            signatures.AppendLine(sig);
        }

        return signatures.ToString().TrimEnd();
    }

    private static string? GetFunctionDescription(CatalogHelper helper, string name)
    {
        if (CatalogHelper.IsSystemFunction(name))
        {
            var argSchema = helper.GetFunctionPropertySchema(name, "offset");
            if (name == "@index")
                return "Returns the 0-based index of the current item when rendering a dynamic list from a template. This function MUST ONLY be available when evaluating template items within a list context.";
            return null;
        }

        return GetDescription(helper.Functions.Get(name));
    }

    private static string FormatArgLabel(CatalogHelper helper, string component, string property, bool required)
    {
        var label = property + (required ? string.Empty : "?");
        var schema = helper.GetPropertySchema(component, property);
        if (schema?.Get("$ref") is string reference && reference.Contains("ComponentId", StringComparison.Ordinal))
            return $"{label} (component ID)";
        if (!SchemaAllowsDataBinding(schema))
            return $"{label} (static)";
        return label;
    }

    private static string? PropertyDetail(CatalogHelper helper, string component, string property)
    {
        var schema = helper.GetPropertySchema(component, property);
        if (schema is null)
            return null;
        var parts = new List<string>();
        if (schema.Get("description") is string description)
            parts.Add(description);
        var values = helper.GetPropertyEnum(component, property);
        if (values is { Count: > 0 })
            parts.Add("Must be one of: " + string.Join(", ", values.Select(v => $"'{v}'")));
        var line = parts.Count > 0 ? $"  - {property}: {string.Join(' ', parts)}" : null;
        if (values is { Count: > 0 })
            return line;
        var structured = ResolveStructured(schema);
        if (structured is null)
            return line;
        var (kind, subProps) = structured.Value;
        var subKeys = string.Join('\n', subProps.Keys.Select(key =>
        {
            var suffix = subProps.Get(key) is PlainMap sub && sub.Get("description") is string text ? $" - {text}" : string.Empty;
            return $"    * {key}{suffix}";
        }));
        var keysHeading = kind == "object" ? "    Map keys:" : "    List of maps keys:";
        return kind == "object"
            ? line is not null ? $"{line}\n{keysHeading}\n{subKeys}" : $"  - {property}: Map with keys:\n{subKeys}"
            : line is not null ? $"{line}\n{keysHeading}\n{subKeys}" : $"  - {property}: List of maps with keys:\n{subKeys}";
    }

    private static bool SchemaAllowsDataBinding(object? schema)
    {
        if (schema is not PlainMap map)
            return false;
        if (map.Get("$ref") is string reference && (reference.Contains("DataBinding", StringComparison.Ordinal)
            || reference.Contains("Dynamic", StringComparison.Ordinal) || reference.Contains("ChildList", StringComparison.Ordinal)))
            return true;
        foreach (var key in new[] { "allOf", "oneOf", "anyOf" })
            if (map.Get(key) is List<object?> subs && subs.Any(SchemaAllowsDataBinding))
                return true;
        if (map.Get("type") is not ("object" or null))
            return false;
        if (map.Get("properties") is not PlainMap props || map.Get("required") is not List<object?> required)
            return false;
        var keys = props.Keys.ToHashSet(StringComparer.Ordinal);
        var requiredSet = required.OfType<string>().ToHashSet(StringComparer.Ordinal);
        if (keys.SetEquals(["@path"]) && requiredSet.Contains("@path"))
            return true;
        return keys.SetEquals(["componentId", "path"]) && requiredSet.Contains("componentId") && requiredSet.Contains("path");
    }

    private static (string Kind, PlainMap Properties)? ResolveStructured(object? schema) =>
        schema is PlainMap map && map.Get("type")?.ToString() == "object" && map.Get("properties") is PlainMap props
            ? ("object", props)
            : schema is PlainMap array && array.Get("type")?.ToString() == "array" && array.Get("items") is PlainMap items
                && items.Get("properties") is PlainMap itemProps ? ("array", itemProps) : null;

    private static string? GetDescription(object? schema)
    {
        if (schema is PlainMap map && map.Get("description") is string description)
            return description;
        return null;
    }

    private static string CatalogInstructions(CatalogHelper helper, CatalogRegistry catalogs, string catalogId, JsonElement definition)
    {
        if (definition.TryGetProperty("instructions", out var raw) && raw.ValueKind == JsonValueKind.String)
        {
            var text = raw.GetString()!;
            text = JsonBlockRegex().Replace(text, match => TranslateJsonBlock(match, catalogs, catalogId) ?? match.Value);
            return string.IsNullOrWhiteSpace(text) ? string.Empty : $"\n\n## Catalog Instructions\n\n{text}";
        }

        return string.Empty;
    }

    private static string? TranslateJsonBlock(Match match, CatalogRegistry catalogs, string catalogId)
    {
        var content = match.Groups[1].Value.Trim();
        if (DirectJson.Compile(content, catalogs, out var messages) is not null)
            return null;
        if (Express.Decompile(messages, catalogs, out var text) is not null)
            return null;
        return $"```\n{Express.Wrap([new ExpressPart(text.Trim(), true)])}\n```";
    }

    [GeneratedRegex(@"```json\s*\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex JsonBlockRegex();
}