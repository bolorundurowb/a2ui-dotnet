using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using A2UI.Core;

namespace A2UI.Agent;

internal static partial class ExpressPromptCatalog
{
    private static readonly string[] SurfaceMessages = ["createSurface", "updateComponents", "updateDataModel", "deleteSurface"];

    internal static string Render(CatalogHelper catalog, CatalogRegistry catalogs, ISet<string>? allowlist)
    {
        var output = new StringBuilder("## Positional Component Signatures\n\nUse these exact positional" +
            " signatures to instantiate components. Do not output property keys:");
        foreach (var component in catalog.Components.Keys.Order(StringComparer.Ordinal))
            RenderComponent(output, catalog, component);
        output.Append("\n\n## Positional Function Signatures\n\nUse these exact positional signatures to instantiate check rules or logic functions:");
        foreach (var function in catalog.Functions.Keys.Order(StringComparer.Ordinal))
            RenderFunction(output, catalog, function);
        if (catalog.Instructions is { Length: > 0 } instructions)
        {
            output.Append("\n\n## Catalog Instructions\n\n");
            output.Append(JsonExample().Replace(instructions.ReplaceLineEndings("\n"),
                match => RenderCatalogExample(match, catalog.CatalogId, catalogs, allowlist)));
        }
        return output.ToString();
    }

    private static string RenderCatalogExample(Match block, string catalogId, CatalogRegistry catalogs, ISet<string>? allowlist)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(block.Groups[1].Value);
        }
        catch (JsonException)
        {
            return block.Value;
        }
        var items = root is JsonArray list ? list.ToArray() : [root];
        if (items.Length == 0 || items.Any(item => item is not JsonObject message ||
            !(SurfaceMessages.Any(message.ContainsKey) || message.ContainsKey("callRendererFunction") || message.ContainsKey("callFunction"))))
            return block.Value;

        var ordinal = 0;
        foreach (var message in items.Cast<JsonObject>())
        {
            ordinal++;
            if (!message.ContainsKey("version"))
                message["version"] = WireMessage.Version;
            foreach (var kind in SurfaceMessages)
            {
                if (message[kind] is not JsonObject operation)
                    continue;
                if (!operation.ContainsKey("surfaceId"))
                    operation["surfaceId"] = "main";
                if (kind == "createSurface" && !operation.ContainsKey("catalogId"))
                    operation["catalogId"] = catalogId;
            }
            if (!message.ContainsKey("callRendererFunction") && message["callFunction"] is JsonObject call)
            {
                if (!call.ContainsKey("catalogId"))
                    call["catalogId"] = catalogId;
                var id = message["functionCallId"]?.DeepClone() ?? JsonValue.Create(FormattableString.Invariant($"call_{ordinal}"));
                message.Remove("callFunction");
                message.Remove("functionCallId");
                message["callRendererFunction"] = new JsonObject { ["callFunction"] = call, ["functionCallId"] = id };
            }
        }

        // An instructional example may refer to a component or function the host pruned.
        if (DirectJson.Compile(root!.ToJsonString(), catalogs, out var messages) is not null ||
            messages.Any(message => !ExpressPrompt.AllowsMessage(allowlist, message.Kind)) ||
            Express.Decompile(messages, catalogs, out var notation) is not null)
            return "";
        return "```\n" + Express.Wrap([new(notation, true)]) + "\n```";
    }

    private static void RenderComponent(StringBuilder output, CatalogHelper catalog, string name)
    {
        var required = catalog.GetComponentRequired(name);
        var args = new List<string>();
        var details = new StringBuilder();
        foreach (var property in catalog.GetComponentProperties(name))
        {
            var schema = catalog.GetPropertySchema(name, property);
            var qualifier = schema?.Get("$ref") is string reference && reference.Contains("ComponentId", StringComparison.Ordinal)
                ? " (component ID)" : AllowsBinding(schema) ? "" : " (static)";
            args.Add(property + (required.Contains(property) ? "" : "?") + qualifier);

            var description = schema?.Get("description") as string;
            var values = catalog.GetPropertyEnum(name, property);
            if (!string.IsNullOrEmpty(description) || values is { Count: > 0 })
            {
                details.Append("\n  - ").Append(property).Append(": ");
                details.Append(description);
                if (values is { Count: > 0 })
                {
                    if (!string.IsNullOrEmpty(description))
                        details.Append(' ');
                    details.Append("Must be one of: ").AppendJoin(", ",
                        values.Select(value => $"'{Convert.ToString(value, CultureInfo.InvariantCulture)}'"));
                }
            }

            var nested = schema?.Get("type") is "array" ? schema.Get("items") as PlainMap : schema;
            if (nested?.Get("type") is "object" && nested.Get("properties") is PlainMap members)
            {
                var array = schema?.Get("type") is "array";
                if (!string.IsNullOrEmpty(description) || values is { Count: > 0 })
                    details.Append(array ? "\n    List of maps keys:" : "\n    Map keys:");
                else
                    details.Append("\n  - ").Append(property).Append(array ? ": List of maps with keys:" : ": Map with keys:");
                foreach (var (key, member) in members)
                {
                    details.Append("\n    * ").Append(key);
                    if (member is PlainMap map && map.Get("description") is string text && text.Length > 0)
                        details.Append(" - ").Append(text);
                }
            }
        }

        WriteSignature(output, name, args, catalog.GetComponentDescription(name));
        output.Append(details);
    }

    private static void RenderFunction(StringBuilder output, CatalogHelper catalog, string name)
    {
        var required = catalog.GetFunctionRequired(name);
        var properties = catalog.GetFunctionProperties(name);
        var schema = catalog.Functions.Get(name) as PlainMap;
        WriteSignature(output, name, properties.Select(property => property + (required.Contains(property) ? "" : "?")),
            schema?.Get("description") as string);
        // Descriptions in the primary schema are authored for models. Inherited definitions determine the signature.
        if (schema?.Get("properties") is not PlainMap top || top.Get("args") is not PlainMap args ||
            args.Get("properties") is not PlainMap arguments)
            return;
        foreach (var property in properties)
            if (arguments.Get(property) is PlainMap argument && argument.Get("description") is string text && text.Length > 0)
                output.Append("\n  - ").Append(property).Append(": ").Append(text);
    }

    private static void WriteSignature(StringBuilder output, string name, IEnumerable<string> arguments, string? description)
    {
        output.Append("\n• ").Append(name).Append('(').AppendJoin(", ", arguments).Append(')');
        if (!string.IsNullOrEmpty(description))
            output.Append("\n  - Description: ").Append(description.Replace("\n", "\n    ", StringComparison.Ordinal));
    }

    private static bool AllowsBinding(object? schema)
    {
        if (schema is not PlainMap map)
            return false;
        if (map.Get("$ref") is string reference && (reference.Contains("DataBinding", StringComparison.Ordinal) ||
            reference.Contains("Dynamic", StringComparison.Ordinal) || reference.Contains("ChildList", StringComparison.Ordinal)))
            return true;
        return new[] { "oneOf", "anyOf", "allOf" }.Any(key =>
            map.Get(key) is List<object?> branches && branches.Any(AllowsBinding));
    }

    [GeneratedRegex(@"```json[^\S\n]*\n(.*?)\n```", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex JsonExample();
}
