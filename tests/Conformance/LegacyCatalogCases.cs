using System.Text;
using System.Text.Json;
using A2UI.Core;

internal static class LegacyCatalogCases
{
    internal static bool Handles(string path, string id) => path == "conformance/core/catalog.yaml" && id is
        "test_v09_basic_catalog_round_trip" or "test_v091_basic_catalog_round_trip" or
        "test_v09_minimal_catalog_round_trip" or "test_mcp_catalog_round_trip" or
        "test_v09_published_basic_catalog_validates_function_calls" or "test_v09_published_basic_catalog_rejects_function_call_extra_key" or
        "test_v09_published_minimal_catalog_validates_function_calls" or "test_v09_published_minimal_catalog_rejects_function_call_extra_key" or
        "test_v091_published_basic_catalog_validates_function_calls" or "test_v091_published_basic_catalog_rejects_function_call_extra_key" or
        "test_v09_basic_catalog_from_json" or "test_catalog_from_json_override_catalog_id" or
        "test_v09_catalog_from_json_user_activation_agent_only_loads" or "test_v09_catalog_from_json_allows_hyphen_identifiers" or
        "test_v09_published_minimal_catalog_is_self_contained" or "test_v091_published_basic_catalog_is_self_contained" or
        "test_v09_published_vegachart_catalog_is_self_contained" or "test_v09_basic_catalog_to_json" or
        "test_v09_catalog_derive_keeps_protocol_version" or "test_v09_basic_validation_schema" or
        "test_v09_custom_validation_schema_flattening";

    internal static void Run(JsonElement test, string assets)
    {
        var action = test.GetProperty("action");
        if (action.ValueEquals("to_json"))
        {
            using var actual = JsonDocument.Parse(LegacyCatalog.BasicV09.ToJson());
            using var expectedFile = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(assets, test.GetProperty("expectFile").GetString()!)));
            CoreCases.Require(CoreCases.Equal(actual.RootElement, expectedFile.RootElement), "The built-in Basic Catalogue differs.");
            return;
        }
        var bytes = test.TryGetProperty("catalogPath", out var path)
            ? File.ReadAllBytes(Path.Combine(assets, path.GetString()!))
            : Encoding.UTF8.GetBytes(test.GetProperty("catalog").GetRawText());
        var id = test.TryGetProperty("catalogId", out var assigned) ? assigned.GetString() : null;
        CoreCases.Require(LegacyCatalog.TryLoad(bytes, id, out var catalog, out var diagnostic), $"Legacy catalogue failed to load: {diagnostic}");
        if (test.GetProperty("action").ValueEquals("round_trip"))
        {
            using var source = JsonDocument.Parse(bytes);
            using var result = JsonDocument.Parse(catalog!.ToJson());
            CoreCases.Require(CoreCases.Equal(source.RootElement, result.RootElement), "Round trip changed the legacy catalogue.");
            return;
        }

        if (action.ValueEquals("validation_schema"))
        {
            var actual = catalog!.CreateValidationSchema();
            using var expectedFile = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(assets, test.GetProperty("expectFile").GetString()!)));
            if (!CoreCases.Equal(actual, expectedFile.RootElement))
                throw new InvalidDataException("Flattened legacy schema differs from the pinned fixture.");
            return;
        }

        var expected = test.GetProperty("expect");
        if (action.ValueEquals("derive"))
        {
            var args = test.GetProperty("args");
            CoreCases.Require(catalog!.TryDerive(args.GetProperty("catalogId").GetString()!,
                args.GetProperty("components").EnumerateArray().Select(item => item.GetString()!), out var derived, out diagnostic),
                $"Catalogue derivation failed: {diagnostic}");
            CoreCases.Require(CoreCases.Equal(derived!.Definition, expected), "Derived catalogue differs.");
            return;
        }
        if (expected.TryGetProperty("selfContained", out var selfContained) && selfContained.GetBoolean())
        {
            diagnostic = catalog!.CreateStandaloneSchema(out var schema);
            CoreCases.Require(diagnostic is null && ContainsOnlyLocalRefs(schema), $"Catalogue is not self-contained: {diagnostic}");
        }
        if (expected.TryGetProperty("matchesBuiltinCatalog", out var matches) && matches.GetBoolean())
            CoreCases.Require(CoreCases.Equal(catalog!.Definition, LegacyCatalog.BasicV09.Definition), "Basic Catalogue differs from the built-in catalogue.");
        if (expected.TryGetProperty("protocolVersion", out var version))
            CoreCases.Require(version.ValueEquals(catalog!.ProtocolVersion), "Catalogue version differs.");
        foreach (var key in new[] { "catalogId", "components", "functions" })
            if (expected.TryGetProperty(key, out var expectedField))
            {
                var actual = catalog!.Definition.GetProperty(key);
                CoreCases.Require(expectedField.ValueKind == JsonValueKind.Array
                    ? actual.EnumerateObject().Select(item => item.Name).Order(StringComparer.Ordinal).SequenceEqual(
                        expectedField.EnumerateArray().Select(item => item.GetString()).Order(StringComparer.Ordinal))
                    : CoreCases.Equal(actual, expectedField), $"Catalogue field '{key}' differs.");
            }
        foreach (var (field, valid) in new[] { ("validComponents", true), ("invalidComponents", false) })
            if (expected.TryGetProperty(field, out var examples))
                foreach (var component in examples.EnumerateArray())
                {
                    var problem = catalog!.ValidateComponent(component);
                    CoreCases.Require((problem is null) == valid,
                        $"Unexpected result for {component.GetRawText()}: {problem}");
                }
    }

    private static bool ContainsOnlyLocalRefs(JsonElement node) => node.ValueKind switch
    {
        JsonValueKind.Object => node.EnumerateObject().All(member =>
            (!member.NameEquals("$ref") || member.Value.GetString()!.StartsWith('#')) && ContainsOnlyLocalRefs(member.Value)),
        JsonValueKind.Array => node.EnumerateArray().All(ContainsOnlyLocalRefs),
        _ => true
    };
}
