using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace A2UI.Core;

// Evaluates the subset used by the pinned protocol and Basic Catalog schemas.
internal sealed class SchemaValidator(Func<string, JsonElement?> resolve, bool deferCatalogItems = false,
    Func<JsonElement, string?, (JsonElement Document, JsonElement Schema)?>? resolveFunction = null,
    Func<string, bool>? hasCatalog = null)
{
    internal A2uiDiagnostic? Validate(JsonElement instance, JsonElement schema, JsonElement document, string? surfaceCatalog = null) =>
        ValidateSafely(() => Evaluate(instance, schema, document, "", 0, surfaceCatalog, new Budget()).Error);

    internal A2uiDiagnostic? ValidateComponent(JsonElement instance, JsonElement schema,
        JsonElement document, JsonElement common, string? surfaceCatalog) =>
        ValidateSafely(() => ValidateComponentCore(instance, schema, document, common, surfaceCatalog));

    private A2uiDiagnostic? ValidateComponentCore(JsonElement instance, JsonElement schema,
        JsonElement document, JsonElement common, string? surfaceCatalog)
    {
        var budget = new Budget();
        var envelope = Evaluate(instance, common.GetProperty("$defs").GetProperty("ComponentCommon"),
            common, "", 0, surfaceCatalog, budget);
        if (envelope.Error is not null)
            return envelope.Error;
        var item = Evaluate(instance, schema, document, "", 0, surfaceCatalog, budget);
        if (item.Error is not null)
            return item.Error;
        foreach (var member in instance.EnumerateObject())
            if (!member.NameEquals("component") && !envelope.Contains(member.Name) && !item.Contains(member.Name))
                return new("unexpectedProperty", WireJson.Path("", member.Name), "Component field is not declared.");
        return null;
    }

    private Result Evaluate(JsonElement value, JsonElement schema, JsonElement document, string path, int depth, string? surfaceCatalog, Budget budget)
    {
        Result Fail(string code, string? location = null) =>
            new(new A2uiDiagnostic(code, location ?? path, "Value does not satisfy the schema constraint."));

        budget.Charge();
        if (depth > 128)
            return Fail("schemaDepth");
        if (schema.ValueKind == JsonValueKind.True)
            return default;
        if (schema.ValueKind == JsonValueKind.False)
            return Fail("unexpectedValue");
        if (!WireJson.IsObject(schema))
            return Fail("invalidSchema");

        if (schema.TryGetProperty("type", out var type) && !(type.ValueKind == JsonValueKind.Array
                ? type.EnumerateArray().Any(entry => MatchesType(value, entry.GetString()))
                : MatchesType(value, type.GetString())))
            return Fail("invalidType");
        if (schema.TryGetProperty("const", out var constant) && !Equal(value, constant))
            return Fail("invalidValue");
        if (schema.TryGetProperty("enum", out var choices) && !choices.EnumerateArray().Any(item => Equal(value, item)))
            return Fail("invalidValue");

        var result = new Result();
        if (schema.TryGetProperty("$ref", out var reference))
        {
            var parts = reference.GetString()!.Split('#', 2);
            if (parts[0] == "catalog.json" && deferCatalogItems)
            {
                // Catalog selection and field closure happen when the surface context is available.
                if (parts.Length == 2 && parts[1] == "/$defs/anyFunction")
                {
                    if (value.TryGetProperty("@call", out var name) && name.GetString() == "@index")
                        return Fail("catalogFunction");
                    if (value.TryGetProperty("args", out var arguments))
                    {
                        if (!WireJson.IsObject(arguments))
                            return Fail("invalidType", WireJson.Path(path, "args"));
                        result.Mark("args");
                    }
                }
                else if (WireJson.IsObject(value))
                {
                    foreach (var property in value.EnumerateObject())
                        result.Mark(property.Name);
                }
            }
            else if (parts[0] == "catalog.json" && parts.Length == 2 &&
                parts[1] == "/$defs/anyFunction" && resolveFunction is not null)
            {
                if (value.TryGetProperty("catalogId", out var catalogId) && catalogId.ValueKind == JsonValueKind.String &&
                    hasCatalog?.Invoke(catalogId.GetString()!) == false)
                    return new(new A2uiDiagnostic("unknownCatalog", WireJson.Path(path, "catalogId"),
                        $"Catalog not found: {catalogId.GetString()}"));
                if (resolveFunction(value, surfaceCatalog) is not { } resolved)
                    return new(new A2uiDiagnostic("unknownCatalogFunction", WireJson.Path(path, "@call"),
                        $"Unrecognized function '{value.GetProperty("@call").GetString()}'."));
                var outcome = Evaluate(value, resolved.Schema, resolved.Document, path, depth + 1, surfaceCatalog, budget);
                if (outcome.Error is not null)
                    return outcome;
                result.Merge(outcome);
            }
            else
            {
                var targetDocument = parts[0].Length == 0 ||
                    document.TryGetProperty("$id", out var id) && id.GetString() == parts[0]
                    ? document : resolve(parts[0]);
                if (targetDocument is null || !TryResolvePointer(targetDocument.Value, parts.Length == 2 ? parts[1] : "", out var target))
                    return Fail("unresolvedReference");
                var referenced = Evaluate(value, target, targetDocument.Value, path, depth + 1, surfaceCatalog, budget);
                if (referenced.Error is not null)
                    return referenced;
                if (parts.Length == 2 && parts[1] == "/$defs/DataBinding" &&
                    targetDocument.Value.TryGetProperty("$id", out var targetId) &&
                    targetId.ValueKind == JsonValueKind.String && ProtocolSchemas.IsCommonTypes(targetId.GetString()!) &&
                    WireJson.IsObject(value) && value.TryGetProperty("@path", out var binding) &&
                    binding.ValueKind == JsonValueKind.String)
                {
                    var bindingPath = binding.GetString()!;
                    var absolutePath = bindingPath.StartsWith('/') ? bindingPath : "/" + bindingPath;
                    if (!DataPointer.TryParse(absolutePath, out _))
                        return new(new A2uiDiagnostic("invalidPath", WireJson.Path(path, "@path"), "Invalid path syntax or depth."));
                }
                if (parts.Length == 2 && parts[1] == "/$defs/DataBinding" &&
                    targetDocument.Value.TryGetProperty("$id", out var legacyId) &&
                    legacyId.ValueKind == JsonValueKind.String &&
                    legacyId.ValueEquals("https://a2ui.org/specification/v0_9/common_types.json") &&
                    WireJson.IsObject(value) && value.TryGetProperty("path", out var legacyPath))
                {
                    var pointer = legacyPath.GetString()!;
                    if (!DataPointer.TryParse(pointer.StartsWith('/') ? pointer : "/" + pointer, out _))
                        return new(new A2uiDiagnostic("invalidPath", WireJson.Path(path, "path"), "Invalid path syntax."));
                }
                result.Merge(referenced);
            }
        }

        foreach (var keyword in new[] { "allOf", "anyOf", "oneOf" })
        {
            if (!schema.TryGetProperty(keyword, out var branches))
                continue;
            var matches = 0;
            Result failure = default;
            foreach (var branch in branches.EnumerateArray())
            {
                var outcome = Evaluate(value, branch, document, path, depth + 1, surfaceCatalog, budget);
                if (outcome.Error is not null)
                {
                    if (keyword == "allOf" || outcome.Error.Code is "unresolvedReference" or "schemaDepth")
                        return outcome;
                    if (failure.Error is null || outcome.Error.Code == "unknownCatalog" ||
                        failure.Error.Code != "unknownCatalog" &&
                        (outcome.Error.Code == "unknownCatalogFunction" ||
                            failure.Error.Code != "unknownCatalogFunction" && outcome.Error.Path.Length > failure.Error.Path.Length))
                        failure = outcome;
                    continue;
                }

                matches++;
                result.Merge(outcome);
            }

            if (keyword != "allOf" && matches == 0)
                return failure.Error is null ? Fail("noMatchingSchema") : failure;
            if (keyword == "oneOf" && matches > 1)
                return Fail("ambiguousSchema");
        }

        if (schema.TryGetProperty("not", out var excluded))
        {
            var outcome = Evaluate(value, excluded, document, path, depth + 1, surfaceCatalog, budget);
            if (outcome.Error is null)
                return Fail("disallowedValue");
            if (outcome.Error.Code is "unresolvedReference" or "schemaDepth")
                return outcome;
        }

        if (schema.TryGetProperty("if", out var condition))
        {
            var outcome = Evaluate(value, condition, document, path, depth + 1, surfaceCatalog, budget);
            if (outcome.Error?.Code is "unresolvedReference" or "schemaDepth")
                return outcome;
            if (outcome.Error is null)
                result.Merge(outcome);
            if (schema.TryGetProperty(outcome.Error is null ? "then" : "else", out var branch))
            {
                outcome = Evaluate(value, branch, document, path, depth + 1, surfaceCatalog, budget);
                if (outcome.Error is not null)
                    return outcome;
                result.Merge(outcome);
            }
        }

        if (WireJson.IsObject(value))
        {
            if (schema.TryGetProperty("required", out var required))
                foreach (var member in required.EnumerateArray())
                    if (!value.TryGetProperty(member.GetString()!, out _))
                        return Fail("missingProperty", WireJson.Path(path, member.GetString()!));

            schema.TryGetProperty("properties", out var properties);
            schema.TryGetProperty("patternProperties", out var patterns);
            schema.TryGetProperty("additionalProperties", out var additional);
            schema.TryGetProperty("unevaluatedProperties", out var unevaluated);
            schema.TryGetProperty("propertyNames", out var names);
            var count = 0;
            foreach (var member in value.EnumerateObject())
            {
                count++;
                var memberPath = WireJson.Path(path, member.Name);
                if (names.ValueKind != JsonValueKind.Undefined)
                {
                    using var name = JsonDocument.Parse(JsonEncodedTextForString(member.Name));
                    var outcome = Evaluate(name.RootElement, names, document, memberPath, depth + 1, surfaceCatalog, budget);
                    if (outcome.Error is not null)
                        return outcome;
                }

                var covered = false;
                if (WireJson.IsObject(properties) && properties.TryGetProperty(member.Name, out var propertySchema))
                {
                    var outcome = Evaluate(member.Value, propertySchema, document, memberPath, depth + 1, surfaceCatalog, budget);
                    if (outcome.Error is not null)
                        return outcome;
                    covered = true;
                }

                if (WireJson.IsObject(patterns))
                    foreach (var pattern in patterns.EnumerateObject())
                        if (budget.MatchesPattern(member.Name, pattern.Name))
                        {
                            var outcome = Evaluate(member.Value, pattern.Value, document, memberPath, depth + 1, surfaceCatalog, budget);
                            if (outcome.Error is not null)
                                return outcome;
                            covered = true;
                        }

                if (!covered && additional.ValueKind != JsonValueKind.Undefined)
                {
                    var outcome = Evaluate(member.Value, additional, document, memberPath, depth + 1, surfaceCatalog, budget);
                    if (outcome.Error is not null)
                        return outcome;
                    covered = true;
                }

                if (!covered && !result.Contains(member.Name) && unevaluated.ValueKind != JsonValueKind.Undefined)
                {
                    var outcome = Evaluate(member.Value, unevaluated, document, memberPath, depth + 1, surfaceCatalog, budget);
                    if (outcome.Error is not null)
                        return outcome;
                    covered = true;
                }

                if (covered)
                    result.Mark(member.Name);
            }

            if (schema.TryGetProperty("minProperties", out var min) && count < min.GetInt32() ||
                schema.TryGetProperty("maxProperties", out var max) && count > max.GetInt32())
                return Fail("propertyCount");
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            if (schema.TryGetProperty("minItems", out var min) && value.GetArrayLength() < min.GetInt32())
                return Fail("itemCount");
            if (schema.TryGetProperty("items", out var items))
            {
                var index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    var outcome = Evaluate(item, items, document, WireJson.Path(path, index++.ToString(CultureInfo.InvariantCulture)), depth + 1, surfaceCatalog, budget);
                    if (outcome.Error is not null)
                        return outcome;
                }
            }

            if (schema.TryGetProperty("contains", out var contains))
            {
                var found = false;
                foreach (var item in value.EnumerateArray())
                {
                    var outcome = Evaluate(item, contains, document, path, depth + 1, surfaceCatalog, budget);
                    if (outcome.Error?.Code is "unresolvedReference" or "schemaDepth")
                        return outcome;
                    found |= outcome.Error is null;
                }
                if (!found)
                    return Fail("missingItem");
            }

            if (schema.TryGetProperty("uniqueItems", out var unique) && unique.ValueKind == JsonValueKind.True)
            {
                var strings = new HashSet<string>(StringComparer.Ordinal);
                var other = new List<JsonElement>();
                var index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    budget.Charge();
                    if (item.ValueKind == JsonValueKind.String ? !strings.Add(item.GetString()!) : IsDuplicate(item))
                        return Fail("duplicateItem", WireJson.Path(path, index.ToString(CultureInfo.InvariantCulture)));
                    index++;
                }

                bool IsDuplicate(JsonElement item)
                {
                    foreach (var previous in other)
                    {
                        budget.Charge();
                        if (Equal(item, previous))
                            return true;
                    }
                    other.Add(item);
                    return false;
                }
            }
        }

        if (value.ValueKind == JsonValueKind.Number &&
            (schema.TryGetProperty("minimum", out var minimum) && value.GetDouble() < minimum.GetDouble() ||
                schema.TryGetProperty("exclusiveMinimum", out var exclusiveMinimum) &&
                exclusiveMinimum.ValueKind == JsonValueKind.Number && value.GetDouble() <= exclusiveMinimum.GetDouble()))
            return Fail("invalidValue");
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()!;
            if (schema.TryGetProperty("pattern", out var pattern) && !budget.MatchesPattern(text, pattern.GetString()!))
                return Fail("invalidPattern");
            if (schema.TryGetProperty("format", out var format) && format.GetString() == "date-time" &&
                !value.TryGetDateTimeOffset(out _))
                return Fail("invalidFormat");
        }

        return result;
    }

    private static A2uiDiagnostic? ValidateSafely(Func<A2uiDiagnostic?> evaluate)
    {
        try
        {
            return evaluate();
        }
        catch (Exception error) when (error is ValidationLimitException or RegexMatchTimeoutException)
        {
            return new("schemaWorkLimit", "", "Schema validation exceeded its work limit.");
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or FormatException or KeyNotFoundException or JsonException)
        {
            return new("invalidSchema", "", "The schema contains an invalid constraint.");
        }
    }

    private sealed class Budget
    {
        private int _remaining = 2_000_000;
        private TimeSpan _regexTime;


        internal void Charge()
        {
            if (--_remaining < 0)
                throw new ValidationLimitException();
        }

        internal bool MatchesPattern(string value, string pattern)
        {
            Charge();
            if (pattern == IdentifierPattern)
                return IsIdentifier(value);
            var remaining = TimeSpan.FromMilliseconds(100) - _regexTime;
            if (remaining <= TimeSpan.Zero)
                throw new ValidationLimitException();
            var start = Stopwatch.GetTimestamp();
            var matches = Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant, remaining);
            _regexTime += Stopwatch.GetElapsedTime(start);
            return matches;
        }
    }

    private sealed class ValidationLimitException : Exception;

    private static string JsonEncodedTextForString(string value) => "\"" + JsonEncodedText.Encode(value) + "\"";

    private const string IdentifierPattern = @"^[\p{XID_Start}_][\p{XID_Continue}]*$";

    internal static A2uiDiagnostic? CheckSchema(JsonElement schema, string path)
    {
        if (schema.ValueKind is JsonValueKind.True or JsonValueKind.False)
            return null;
        if (!WireJson.IsObject(schema))
            return new("invalidSchema", path, "Expected a schema object or boolean.");

        foreach (var property in schema.EnumerateObject())
        {
            var value = property.Value;
            var memberPath = WireJson.Path(path, property.Name);
            switch (property.Name)
            {
                case "$defs":
                case "properties":
                case "patternProperties":
                    if (!WireJson.IsObject(value))
                        return Invalid();
                    foreach (var child in value.EnumerateObject())
                    {
                        var childPath = WireJson.Path(memberPath, child.Name);
                        if (property.Name == "patternProperties" && !IsPattern(child.Name))
                            return new("invalidSchema", childPath, "Invalid schema pattern.");
                        if (CheckSchema(child.Value, childPath) is { } problem)
                            return problem;
                    }
                    break;
                case "allOf":
                case "anyOf":
                case "oneOf":
                    if (value.ValueKind != JsonValueKind.Array)
                        return Invalid();
                    var index = 0;
                    foreach (var child in value.EnumerateArray())
                        if (CheckSchema(child, WireJson.Path(memberPath, (index++).ToString(CultureInfo.InvariantCulture))) is { } problem)
                            return problem;
                    break;
                case "not":
                case "if":
                case "then":
                case "else":
                case "items":
                case "contains":
                case "propertyNames":
                case "additionalProperties":
                case "unevaluatedProperties":
                    if (CheckSchema(value, memberPath) is { } nested)
                        return nested;
                    break;
                case "pattern":
                    if (value.ValueKind != JsonValueKind.String || !IsPattern(value.GetString()!))
                        return Invalid();
                    break;
                case "type":
                    if (value.ValueKind != JsonValueKind.String &&
                        (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String)))
                        return Invalid();
                    break;
                case "required":
                    if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
                        return Invalid();
                    break;
                case "enum":
                    if (value.ValueKind != JsonValueKind.Array)
                        return Invalid();
                    break;
                case "minItems":
                case "minProperties":
                case "maxProperties":
                    if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var count) || count < 0)
                        return Invalid();
                    break;
                case "minimum":
                    if (value.ValueKind != JsonValueKind.Number)
                        return Invalid();
                    break;
                case "$ref":
                case "format":
                    if (value.ValueKind != JsonValueKind.String)
                        return Invalid();
                    break;
                case "uniqueItems":
                    if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        return Invalid();
                    break;
            }

            A2uiDiagnostic Invalid() => new("invalidSchema", memberPath, "Invalid schema constraint.");
        }
        return null;
    }

    private static bool IsPattern(string pattern)
    {
        if (pattern == IdentifierPattern)
            return true;
        try
        {
            _ = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    internal static bool IsIdentifier(string value) => UnicodeIdentifiers.IsIdentifier(value);

    private static bool Equal(JsonElement left, JsonElement right) =>
        JsonNode.DeepEquals(JsonNode.Parse(left.GetRawText()), JsonNode.Parse(right.GetRawText()));

    private static bool MatchesType(JsonElement value, string? type) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        "number" => value.ValueKind == JsonValueKind.Number,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number) &&
            decimal.Truncate(number) == number,
        _ => false
    };

    internal static bool TryResolvePointer(JsonElement document, string fragment, out JsonElement target)
    {
        target = document;
        if (fragment.Length == 0)
            return true;
        var pointer = Uri.UnescapeDataString(fragment);
        if (!pointer.StartsWith('/'))
            return false;

        foreach (var segment in pointer[1..].Split('/'))
        {
            var key = segment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (WireJson.IsObject(target) && target.TryGetProperty(key, out var property))
                target = property;
            else if (target.ValueKind == JsonValueKind.Array &&
                int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var index) &&
                index < target.GetArrayLength() && key == index.ToString(CultureInfo.InvariantCulture))
                target = target[index];
            else
                return false;
        }

        return true;
    }

    private struct Result(A2uiDiagnostic? error)
    {
        private HashSet<string>? _evaluated;
        internal A2uiDiagnostic? Error { get; } = error;
        internal bool Contains(string property) => _evaluated?.Contains(property) == true;
        internal void Mark(string property) => (_evaluated ??= new(StringComparer.Ordinal)).Add(property);
        internal void Merge(Result other)
        {
            if (other._evaluated is not null)
                (_evaluated ??= new(StringComparer.Ordinal)).UnionWith(other._evaluated);
        }
    }
}
