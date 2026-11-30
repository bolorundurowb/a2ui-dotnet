using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Core;

namespace A2UI.Agent.Experimental;

/// <summary>Compiles and decompiles experimental A2UI 1.0 Elemental inference blocks.</summary>
public static class Elemental
{
    /// <summary>Compiles an unwrapped Elemental block to validated A2UI messages.</summary>
    /// <param name="source">The Elemental markup.</param>
    /// <param name="catalogs">Registered catalogues available to the block.</param>
    /// <param name="messages">The validated messages on success, or an empty list on failure.</param>
    /// <returns>The diagnostic on failure, or null on success.</returns>
    public static A2uiDiagnostic? Compile(string source, CatalogRegistry catalogs, out IReadOnlyList<WireMessage> messages) =>
        ExperimentalTree.Compile(source, catalogs, () => Read(source, catalogs), out messages);

    private static JsonArray Read(string source, CatalogRegistry catalogs)
    {
        var reader = new Reader(source);
        var messages = new JsonArray();
        while (reader.More())
        {
            var (tag, attributes, empty) = reader.Open();
            if (tag == "ui-delete-surface")
            {
                var id = Required(attributes, "surface-id");
                RequireAttributes(attributes, "surface-id");
                if (!empty)
                    reader.Close(tag);
                messages.Add((JsonNode)ExperimentalTree.Message("deleteSurface", new() { ["surfaceId"] = id }));
                continue;
            }
            if (tag != "body")
                throw new ExperimentalValidationException($"Expected a body or surface deletion, got '{tag}'.");
            var surfaceId = Required(attributes, "id");
            RequireAttributes(attributes, "id", "update", "catalog-id", "send-data-model");
            if (attributes.ContainsKey("update"))
            {
                while (!empty && !reader.AtClose)
                {
                    var (value, path) = reader.Script();
                    var update = new JsonObject { ["surfaceId"] = surfaceId };
                    if (path is not null)
                        update["path"] = path;
                    update.Add("value", value);
                    messages.Add((JsonNode)ExperimentalTree.Message("updateDataModel", update));
                }
            }
            else
            {
                var catalog = ExperimentalTree.CatalogId(catalogs, attributes.GetValueOrDefault("catalog-id"));
                var payload = new JsonObject { ["surfaceId"] = surfaceId, ["catalogId"] = catalog };
                if (attributes.TryGetValue("send-data-model", out var send))
                    payload["sendDataModel"] = send is not "false";
                if (!empty && reader.AtTag("script"))
                {
                    var (data, path) = reader.Script();
                    if (path is not (null or "/"))
                        throw new ExperimentalValidationException("A create-surface script must set the root data model.");
                    payload["dataModel"] = data;
                }
                if (!empty && !reader.AtClose)
                    payload["components"] = ExperimentalTree.Flatten(ReadComponent(reader, catalogs, catalog, 0), catalogs, catalog);
                messages.Add((JsonNode)ExperimentalTree.Message("createSurface", payload));
            }
            if (!empty)
                reader.Close(tag);
        }
        return messages;
    }

    private static ExperimentalNode ReadComponent(Reader reader, CatalogRegistry catalogs, string catalog, int depth)
    {
        if (depth >= ExperimentalTree.MaxDepth)
            throw new FormatException("Elemental component nesting exceeds the depth limit.");
        var (tag, attributes, empty) = reader.Open();
        var selected = attributes.GetValueOrDefault("catalog-id") ?? catalog;
        if (!tag.StartsWith("ui-", StringComparison.Ordinal) ||
            !catalogs.TryGetDefinition(selected, out var definition) ||
            !definition.TryGetProperty("components", out var components))
            throw new ExperimentalValidationException($"Unknown Elemental component '{tag}'.");
        var type = components.EnumerateObject().Select(item => item.Name)
            .FirstOrDefault(name => "ui-" + Kebab(name) == tag)
            ?? throw new ExperimentalValidationException($"Unknown Elemental component '{tag}'.");
        var schema = ExperimentalTree.Properties(catalogs, selected, type);
        var properties = new JsonObject();
        foreach (var (attribute, raw) in attributes)
        {
            if (attribute == "catalog-id")
            {
                properties.Add("@catalogId", Required(attributes, attribute));
                continue;
            }
            var field = schema.ValueKind == JsonValueKind.Object
                ? schema.EnumerateObject().Select(property => property.Name).FirstOrDefault(name => Kebab(name) == attribute)
                : null;
            field ??= attribute;
            var value = raw ?? "true";
            var propertySchema = schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty(field, out var property)
                ? property : default;
            properties.Add(field, ParseAttribute(value, propertySchema));
        }
        var children = new List<ExperimentalNode>();
        if (!empty)
        {
            while (!reader.AtClose)
                children.Add(ReadComponent(reader, catalogs, catalog, depth + 1));
            reader.Close(tag);
        }
        return new(type, properties, children);
    }

    private static JsonNode? ParseAttribute(string value, JsonElement schema)
    {
        if (value.StartsWith("{", StringComparison.Ordinal) || value.StartsWith("[", StringComparison.Ordinal) ||
            value.StartsWith("\"", StringComparison.Ordinal))
            return JsonNode.Parse(value);
        if (schema.ValueKind == JsonValueKind.Object)
        {
            var type = schema.TryGetProperty("type", out var declared) && declared.ValueKind == JsonValueKind.String
                ? declared.GetString() : null;
            var reference = schema.TryGetProperty("$ref", out var target) ? target.GetString() : null;
            if (type is "boolean" or "number" or "integer" || reference?.Split('/')[^1] is "DynamicBoolean" or "DynamicNumber")
                return JsonNode.Parse(value);
        }
        return JsonValue.Create(value);
    }

    /// <summary>Writes messages that can be represented in experimental Elemental notation.</summary>
    /// <param name="messages">The ordered messages, with surface components in parent-first tree order.</param>
    /// <param name="catalogs">Catalogues used to identify child properties.</param>
    /// <returns>An unwrapped Elemental block.</returns>
    /// <exception cref="ArgumentException">A message cannot be represented in this format.</exception>
    public static string Decompile(IEnumerable<WireMessage> messages, CatalogRegistry catalogs)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(catalogs);
        var result = new StringBuilder();
        foreach (var message in messages)
        {
            var payload = message.Payload;
            var id = payload.GetProperty("surfaceId").GetString()!;
            switch (message.Kind)
            {
                case "createSurface":
                    ExperimentalTree.RequireFields(payload, "surfaceId", "catalogId", "components", "dataModel", "sendDataModel");
                    if (!payload.TryGetProperty("catalogId", out var catalogValue))
                        throw new ArgumentException("This format requires a surface catalog.", nameof(messages));
                    var catalog = ExperimentalTree.CatalogId(catalogs, catalogValue.GetString());
                    result.Append("<body");
                    Attribute("id", id);
                    if (catalogs.CatalogIds.Count != 1)
                        Attribute("catalog-id", catalog);
                    if (payload.TryGetProperty("sendDataModel", out var send))
                        Attribute("send-data-model", send.GetRawText());
                    result.AppendLine(">");
                    if (payload.TryGetProperty("dataModel", out var data))
                        Script(data);
                    if (payload.TryGetProperty("components", out var components))
                        Component(ExperimentalTree.Expand(components, catalogs, catalog));
                    result.AppendLine("</body>");
                    break;
                case "updateDataModel":
                    ExperimentalTree.RequireFields(payload, "surfaceId", "path", "value");
                    result.Append("<body");
                    Attribute("id", id);
                    result.AppendLine(" update>");
                    if (!payload.TryGetProperty("value", out var value))
                        throw new ArgumentException("Elemental data updates require a value.", nameof(messages));
                    Script(value, payload.TryGetProperty("path", out var path) ? path.GetString() : null);
                    result.AppendLine("</body>");
                    break;
                case "deleteSurface":
                    ExperimentalTree.RequireFields(payload, "surfaceId");
                    result.Append("<ui-delete-surface");
                    Attribute("surface-id", id);
                    result.AppendLine(" />");
                    break;
                default:
                    throw new ArgumentException($"Elemental cannot represent '{message.Kind}'.", nameof(messages));
            }
        }
        return result.ToString().TrimEnd();

        void Attribute(string name, string value) =>
            result.Append(' ').Append(name).Append("=\"").Append(WebUtility.HtmlEncode(value)).Append('"');

        void Script(JsonElement value, string? path = null)
        {
            result.Append("<script type=\"application/json\"");
            if (path is not null)
                Attribute("path", path);
            result.Append('>').Append(value.GetRawText().Replace("<", "\\u003c", StringComparison.Ordinal)).AppendLine("</script>");
        }

        void Component(ExperimentalNode node)
        {
            var tag = "ui-" + Kebab(node.Type);
            result.Append('<').Append(tag);
            foreach (var (name, value) in node.Properties)
            {
                var written = value is JsonValue scalar && scalar.TryGetValue<string>(out var literal) &&
                    (literal.Length == 0 || literal[0] is not ('{' or '[' or '"'))
                    ? literal : value?.ToJsonString() ?? "null";
                Attribute(name == "@catalogId" ? "catalog-id" : Kebab(name), written);
            }
            if (node.Children.Count == 0)
            {
                result.AppendLine(" />");
                return;
            }
            result.AppendLine(">");
            foreach (var child in node.Children)
                Component(child);
            result.Append("</").Append(tag).AppendLine(">");
        }
    }

    private static string Required(Dictionary<string, string?> attributes, string name) =>
        attributes.GetValueOrDefault(name) ?? throw new ExperimentalValidationException($"Missing '{name}' attribute.");

    private static void RequireAttributes(Dictionary<string, string?> attributes, params string[] allowed)
    {
        foreach (var name in attributes.Keys)
            if (!allowed.Contains(name, StringComparer.Ordinal))
                throw new ExperimentalValidationException($"Unexpected attribute '{name}'.");
    }

    private static string Kebab(string name)
    {
        var result = new StringBuilder();
        foreach (var character in name)
        {
            if (char.IsUpper(character) && result.Length != 0)
                result.Append('-');
            result.Append(char.ToLowerInvariant(character));
        }
        return result.ToString();
    }

    private sealed class Reader(string source)
    {
        private int _position;

        internal bool More()
        {
            while (_position < source.Length)
            {
                if (char.IsWhiteSpace(source[_position]))
                    _position++;
                else if (Remaining.StartsWith("<!--", StringComparison.Ordinal))
                {
                    var end = source.IndexOf("-->", _position + 4, StringComparison.Ordinal);
                    if (end < 0)
                        throw new FormatException("Unclosed Elemental comment.");
                    _position = end + 3;
                }
                else
                    return true;
            }
            return false;
        }

        private ReadOnlySpan<char> Remaining => source.AsSpan(_position);

        internal bool AtClose => More() && Remaining.StartsWith("</", StringComparison.Ordinal);

        internal bool AtTag(string tag) => More() && Remaining.StartsWith("<" + tag, StringComparison.Ordinal) &&
            Remaining.Length > tag.Length + 1 && (char.IsWhiteSpace(Remaining[tag.Length + 1]) || Remaining[tag.Length + 1] == '>');

        internal (string Tag, Dictionary<string, string?> Attributes, bool Empty) Open()
        {
            More();
            Expect("<");
            var tag = Name();
            var attributes = new Dictionary<string, string?>(StringComparer.Ordinal);
            while (More())
            {
                if (Take("/>"))
                    return (tag, attributes, true);
                if (Take(">"))
                    return (tag, attributes, false);
                var name = Name();
                More();
                var value = Take("=") ? AttributeValue() : null;
                if (!attributes.TryAdd(name, value))
                    throw new FormatException($"Duplicate attribute '{name}'.");
            }
            throw new FormatException("Incomplete Elemental tag.");
        }

        internal void Close(string tag)
        {
            More();
            Expect("</");
            if (Name() != tag)
                throw new FormatException($"Expected closing tag for '{tag}'.");
            More();
            Expect(">");
        }

        internal (JsonNode? Value, string? Path) Script()
        {
            var (tag, attributes, empty) = Open();
            if (tag != "script" || empty || Required(attributes, "type") != "application/json")
                throw new ExperimentalValidationException("Expected a JSON script slot.");
            RequireAttributes(attributes, "type", "path");
            var end = source.IndexOf("</script>", _position, StringComparison.OrdinalIgnoreCase);
            if (end < 0)
                throw new FormatException("Unclosed JSON script slot.");
            var value = JsonNode.Parse(source[_position..end]);
            _position = end;
            Close(tag);
            return (value, attributes.GetValueOrDefault("path"));
        }

        private string Name()
        {
            var start = _position;
            while (_position < source.Length && (char.IsAsciiLetterOrDigit(source[_position]) ||
                source[_position] is '-' or '_' or '@'))
                _position++;
            if (start == _position)
                throw new FormatException($"Expected a name at offset {_position}.");
            return source[start.._position].ToLowerInvariant();
        }

        private string AttributeValue()
        {
            More();
            if (Remaining.IsEmpty || Remaining[0] is not ('\'' or '"'))
                throw new FormatException("Expected a quoted attribute.");
            var end = source.IndexOf(source[_position], _position + 1);
            if (end < 0)
                throw new FormatException("Unclosed attribute value.");
            var value = WebUtility.HtmlDecode(source[(_position + 1)..end]);
            _position = end + 1;
            return value;
        }

        private bool Take(string token)
        {
            if (!Remaining.StartsWith(token, StringComparison.Ordinal))
                return false;
            _position += token.Length;
            return true;
        }

        private void Expect(string token)
        {
            if (!Take(token))
                throw new FormatException($"Expected '{token}' at offset {_position}.");
        }
    }
}
