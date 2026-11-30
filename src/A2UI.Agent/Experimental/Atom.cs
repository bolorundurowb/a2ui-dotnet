using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Core;

namespace A2UI.Agent.Experimental;

/// <summary>Compiles and decompiles experimental A2UI 1.0 Atom inference blocks.</summary>
public static class Atom
{
    /// <summary>Compiles an unwrapped Atom block to validated A2UI messages.</summary>
    /// <param name="source">The S-expression forms.</param>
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
            reader.Expect('(');
            var form = reader.Symbol();
            var id = reader.String();
            var properties = reader.Properties();
            reader.Expect(')');
            var payload = new JsonObject { ["surfaceId"] = id };
            switch (form)
            {
                case "surface":
                    var catalog = ExperimentalTree.CatalogId(catalogs, properties["catalogId"]?.GetValue<string>());
                    properties.Remove("catalogId");
                    payload["catalogId"] = catalog;
                    payload["dataModel"] = new JsonObject();
                    foreach (var (name, value) in properties)
                    {
                        if (name is not ("dataModel" or "sendDataModel" or "metadata"))
                            throw new ExperimentalValidationException($"Unknown surface property '{name}'.");
                        payload[name] = value?.DeepClone();
                    }
                    payload["components"] = ExperimentalTree.Flatten(reader.Component(0), catalogs, catalog);
                    messages.Add((JsonNode)ExperimentalTree.Message("createSurface", payload));
                    break;
                case "updateDataModel":
                    foreach (var (name, value) in properties)
                    {
                        if (name is not ("path" or "value"))
                            throw new ExperimentalValidationException($"Unknown update property '{name}'.");
                        payload.Add(name, value?.DeepClone());
                    }
                    messages.Add((JsonNode)ExperimentalTree.Message(form, payload));
                    break;
                case "deleteSurface" when properties.Count == 0:
                    messages.Add((JsonNode)ExperimentalTree.Message(form, payload));
                    break;
                default:
                    throw new ExperimentalValidationException($"Unsupported Atom form '{form}'.");
            }
        }
        return messages;
    }

    /// <summary>Writes messages that can be represented in experimental Atom notation.</summary>
    /// <param name="messages">The ordered messages, with surface components in parent-first tree order.</param>
    /// <param name="catalogs">Catalogues used to identify child properties.</param>
    /// <returns>An unwrapped Atom block.</returns>
    /// <exception cref="ArgumentException">A message cannot be represented in this format.</exception>
    public static string Decompile(IEnumerable<WireMessage> messages, CatalogRegistry catalogs)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(catalogs);
        var result = new StringBuilder();
        foreach (var message in messages)
        {
            var payload = message.Payload;
            var id = payload.GetProperty("surfaceId").GetRawText();
            switch (message.Kind)
            {
                case "createSurface":
                    ExperimentalTree.RequireFields(payload, "surfaceId", "catalogId", "components", "dataModel", "sendDataModel", "metadata");
                    if (!payload.TryGetProperty("catalogId", out var catalogValue))
                        throw new ArgumentException("This format requires a surface catalog.", nameof(messages));
                    var catalog = ExperimentalTree.CatalogId(catalogs, catalogValue.GetString());
                    if (!payload.TryGetProperty("components", out _))
                        throw new ArgumentException("Atom requires inline components.", nameof(messages));
                    result.Append("(surface ").Append(id);
                    if (catalogs.CatalogIds.Count != 1)
                        WriteProperty("catalogId", payload.GetProperty("catalogId").GetRawText());
                    foreach (var property in payload.EnumerateObject())
                        if (property.Name is "sendDataModel" or "metadata" ||
                            property.Name == "dataModel" && property.Value.GetRawText().Trim() != "{}")
                            WriteProperty(property.Name, property.Value.GetRawText());
                    result.AppendLine(")");
                    WriteComponent(ExperimentalTree.Expand(payload.GetProperty("components"), catalogs, catalog));
                    result.AppendLine();
                    break;
                case "updateDataModel":
                    ExperimentalTree.RequireFields(payload, "surfaceId", "path", "value");
                    result.Append("(updateDataModel ").Append(id);
                    foreach (var property in payload.EnumerateObject())
                        if (property.Name != "surfaceId")
                            WriteProperty(property.Name, property.Value.GetRawText());
                    result.AppendLine(")");
                    break;
                case "deleteSurface":
                    ExperimentalTree.RequireFields(payload, "surfaceId");
                    result.Append("(deleteSurface ").Append(id).AppendLine(")");
                    break;
                default:
                    throw new ArgumentException($"Atom cannot represent '{message.Kind}'.", nameof(messages));
            }
        }
        return result.ToString().TrimEnd();

        void WriteProperty(string name, string json) => result.Append(" :").Append(name).Append(' ').Append(json);

        void WriteComponent(ExperimentalNode node)
        {
            result.Append('(').Append(node.Type);
            foreach (var (name, value) in node.Properties)
                WriteProperty(name, value?.ToJsonString() ?? "null");
            foreach (var child in node.Children)
            {
                result.Append(' ');
                WriteComponent(child);
            }
            result.Append(')');
        }
    }

    private sealed class Reader(string source)
    {
        private readonly byte[] _utf8 = Encoding.UTF8.GetBytes(source);
        private int _position;
        private int _lastJsonEnd;
        private int _lastJsonByteEnd;

        internal bool More() => Next() != '\0';

        internal char Next()
        {
            while (_position < source.Length)
            {
                if (char.IsWhiteSpace(source[_position]))
                    _position++;
                else if (source[_position] == ';')
                    while (_position < source.Length && source[_position] != '\n') _position++;
                else if (source[_position] == '\0')
                    throw new FormatException($"Unexpected NUL at offset {_position}.");
                else
                    return source[_position];
            }
            return '\0';
        }

        internal void Expect(char value)
        {
            if (Next() != value)
                throw new FormatException($"Expected '{value}' at offset {_position}.");
            _position++;
        }

        internal string Symbol()
        {
            Next();
            var start = _position;
            while (_position < source.Length && !char.IsWhiteSpace(source[_position]) &&
                source[_position] is not ('(' or ')' or ':' or '[' or ']' or '{' or '}' or '"' or ';' or '\0'))
                _position++;
            if (start == _position)
                throw new FormatException($"Expected a symbol at offset {_position}.");
            return source[start.._position];
        }

        internal string String() => Next() == '"' ? JsonValueAtPosition()!.GetValue<string>()
            : throw new FormatException($"Expected a quoted string at offset {_position}.");

        internal JsonObject Properties()
        {
            var properties = new JsonObject();
            while (Next() == ':')
            {
                _position++;
                var name = Symbol();
                if (properties.ContainsKey(name))
                    throw new FormatException($"Duplicate property '{name}'.");
                var value = Next() switch
                {
                    '"' or '[' or '{' => JsonValueAtPosition(),
                    _ => ParseScalar(Symbol())
                };
                properties.Add(name, value);
            }
            return properties;
        }

        internal ExperimentalNode Component(int depth)
        {
            if (depth >= ExperimentalTree.MaxDepth)
                throw new FormatException("Atom component nesting exceeds the depth limit.");
            Expect('(');
            var type = Symbol();
            var properties = new JsonObject();
            var children = new List<ExperimentalNode>();
            while (Next() is ':' or '(')
            {
                if (Next() == '(')
                    children.Add(Component(depth + 1));
                else
                    foreach (var (name, value) in Properties())
                    {
                        if (properties.ContainsKey(name))
                            throw new FormatException($"Duplicate property '{name}'.");
                        properties.Add(name, value?.DeepClone());
                    }
            }
            Expect(')');
            return new(type, properties, children);
        }

        private JsonNode? JsonValueAtPosition()
        {
            var start = _lastJsonByteEnd + Encoding.UTF8.GetByteCount(source.AsSpan(_lastJsonEnd, _position - _lastJsonEnd));
            var reader = new Utf8JsonReader(_utf8.AsSpan(start));
            var value = JsonNode.Parse(ref reader);
            var length = checked((int)reader.BytesConsumed);
            _position += Encoding.UTF8.GetCharCount(_utf8.AsSpan(start, length));
            _lastJsonEnd = _position;
            _lastJsonByteEnd = start + length;
            return value;
        }

        private static JsonNode? ParseScalar(string value)
        {
            try { return JsonNode.Parse(value); }
            catch (JsonException) { return JsonValue.Create(value); }
        }
    }
}
